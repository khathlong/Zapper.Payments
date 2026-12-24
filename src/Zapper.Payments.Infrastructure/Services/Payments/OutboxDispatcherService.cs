using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Application.Models.Payments;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Models.Payments;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Payments;

/// <summary>
/// Sends outbox rows to Acme, at least once and safely: every resend reuses the stored TransactionID, and nothing is
/// sent after the payment's expiry. Each row is handled in its own scope, and Acme is never called inside a
/// transaction.
/// </summary>
internal sealed partial class OutboxDispatcherService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcherService> logger) : IOutboxDispatcherService
{
    private const int MaxErrorLength = 2000;

    private static readonly PaymentStatus[] Settled =
    [
        PaymentStatus.Approved, PaymentStatus.Declined, PaymentStatus.Failed,
        PaymentStatus.Reversed, PaymentStatus.PartiallyRefunded, PaymentStatus.Refunded,
    ];

    private readonly string instanceId = Truncate($"{Environment.MachineName}:{Guid.CreateVersion7():N}", 100);

    public async Task<DispatchBatchResult> DispatchBatchAsync(
        int batchSize, TimeSpan lease, CancellationToken cancellationToken)
    {
        var claimed = await ClaimAsync(batchSize, lease, cancellationToken);
        var finished = new ConcurrentQueue<DateTimeOffset>();

        await Task.WhenAll(claimed.Select(async row =>
        {
            if (await HandleAsync(row, cancellationToken))
            {
                finished.Enqueue(timeProvider.GetUtcNow());
            }
        }));

        return new DispatchBatchResult(claimed.Count, finished);
    }

    private async Task<List<OutboxMessage>> ClaimAsync(
        int batchSize, TimeSpan lease, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = Db(scope);

        // Read first: a failure after the claim would strand the claimed rows until their lease ran out.
        var oldest = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .MinAsync(m => (DateTimeOffset?)m.CreatedAt, cancellationToken);
        Telemetry.OutboxBacklogAge.Record(oldest is { } at ? (timeProvider.GetUtcNow() - at).TotalSeconds : 0);

        return await ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var due = await db.OutboxMessages
                    .FromSql($"""
                        SELECT o.*, o.xmin FROM outbox_messages AS o
                        WHERE o.processed_at IS NULL AND o.available_at <= {now}
                          AND (o.locked_until IS NULL OR o.locked_until < {now})
                        ORDER BY o.available_at
                        LIMIT {batchSize}
                        FOR UPDATE SKIP LOCKED
                        """)
                    .ToListAsync(ct);

                foreach (var row in due)
                {
                    row.LockedBy = instanceId;
                    row.LockedUntil = now + lease;
                    row.ClaimCount++;
                }

                await db.SaveChangesAsync(ct);
                return due;
            },
            cancellationToken);
    }

    /// <summary>True when the row was marked processed or released; false when it keeps its lease.</summary>
    private async Task<bool> HandleAsync(OutboxMessage row, CancellationToken cancellationToken)
    {
        // The stored trace parent joins this to the request that accepted the payment.
        ActivityContext.TryParse(row.TraceParent, null, out var parent);
        using var activity = Telemetry.ActivitySource.StartActivity("outbox.dispatch", ActivityKind.Consumer, parent);
        activity?.SetTag("payment.id", row.PaymentId);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = Db(scope);
            var updater = scope.ServiceProvider.GetRequiredService<IPaymentProjectionUpdaterService>();

            var (submission, expired) = await ConcurrencyRetryHelper.ExecuteAsync(
                db, ct => PrepareAsync(db, updater, row.Id, ct), cancellationToken);
            if (expired)
            {
                // Counted here: the unit above can run more than once.
                expired = true;
            }

            if (submission is null)
            {
                return true;
            }

            using var logScope = logger.BeginPaymentScope(submission.Payment);
            var client = scope.ServiceProvider.GetRequiredService<IAcmeClientService>();
            var outcome = await client.SubmitPaymentAsync(
                submission.Payment, submission.Card, submission.SubMerchant, cancellationToken);

            var name = outcome.Value!.GetType().Name;
            activity?.SetTag("outcome", name);
            activity?.SetTag("attempt", submission.Attempt);
            Telemetry.OutboxDispatched.Add(1, new KeyValuePair<string, object?>("outcome", name));
            if (outcome.Value is Misconfigured)
            {
                Telemetry.AcmeMisconfigured.Add(1);
                LogMisconfigured(logger);
            }
            else if (outcome.Value is Rejected)
            {
                LogRejected(logger);
            }

            await ConcurrencyRetryHelper.ExecuteAsync(
                db, ct => CompleteAsync(db, updater, row.Id, submission, outcome, ct), cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cut off by shutdown: the lease runs out and the row is handled again.
            return false;
        }
        catch (Exception exception)
        {
            LogFailed(logger, exception, row.Id, row.PaymentId);
            return await ReleaseAfterErrorAsync(row.Id, exception, cancellationToken);
        }
    }

    /// <summary>Settles the row without sending, or records the attempt that is about to be made.</summary>
    private async Task<(ClaimedSubmission? Submission, bool Expired)> PrepareAsync(
        PaymentsDbContext db, IPaymentProjectionUpdaterService updater, Guid rowId, CancellationToken cancellationToken)
    {
        var row = await db.OutboxMessages.SingleAsync(m => m.Id == rowId, cancellationToken);
        if (row.ProcessedAt is not null || row.LockedBy != instanceId)
        {
            return (null, false);
        }

        var payment = await db.Payments.SingleAsync(p => p.Id == row.PaymentId, cancellationToken);
        using var logScope = logger.BeginPaymentScope(payment);
        var now = timeProvider.GetUtcNow();

        var expired = false;

        if (Settled.Contains(payment.Status))
        {
            MarkProcessed(row, now);
        }
        else if (now > payment.ExpiresAt)
        {
            var sent = row.FirstSentAt is not null;
            await updater.ApplyAsync(
                payment,
                [sent
                    ? OutcomeEventHelper.Unresolved("expired-after-possible-send", row.Attempts, now)
                    : OutcomeEventHelper.Expired(now)],
                cancellationToken);
            MarkProcessed(row, now);
            Telemetry.PaymentsExpired.Add(1);
            LogExpired(logger, sent);
        }
        else if (DispatchScheduleHelper.AttemptsExhausted(row.Attempts, row.ClaimCount))
        {
            const string reason = "dispatch-attempts-exhausted";
            await updater.ApplyAsync(
                payment,
                [row.FirstSentAt is null
                    ? OutcomeEventHelper.Failed(reason, now)
                    : OutcomeEventHelper.Unresolved(reason, row.Attempts, now)],
                cancellationToken);
            MarkProcessed(row, now);
            LogExhausted(logger, row.Attempts, row.ClaimCount);
        }
        else
        {
            var card = await db.StoredCards.AsNoTracking()
                .SingleAsync(c => c.Id == payment.StoredCardId, cancellationToken);
            var subMerchant = await db.SubMerchants.AsNoTracking()
                .SingleAsync(m => m.Id == payment.SubMerchantId, cancellationToken);

            // Committed before the call, so a crash still records that Acme may have the request.
            var firstSentBefore = row.FirstSentAt;
            row.Attempts++;
            row.FirstSentAt ??= now;
            payment.LastSentAt = now;
            await updater.ApplyAsync(
                payment, [OutcomeEventHelper.Submitted(row.Attempts, now)], cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            var recorded = new ClaimedSubmission(
                payment, card, subMerchant, row.Attempts, row.ClaimCount, firstSentBefore);
            return (recorded, false);
        }

        await db.SaveChangesAsync(cancellationToken);
        return (null, expired);
    }

    private async Task CompleteAsync(
        PaymentsDbContext db,
        IPaymentProjectionUpdaterService updater,
        Guid rowId,
        ClaimedSubmission submission,
        GatewayOutcome outcome,
        CancellationToken cancellationToken)
    {
        var row = await db.OutboxMessages.SingleAsync(m => m.Id == rowId, cancellationToken);
        var payment = await db.Payments.SingleAsync(p => p.Id == submission.Payment.Id, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var handling = OutcomeEventHelper.ForSubmission(
            outcome,
            payment.TransactionId,
            submission.Attempt,
            submission.FirstSentBefore is not null,
            now);

        if (handling.Events.Count > 0)
        {
            await updater.ApplyAsync(payment, handling.Events, cancellationToken);
        }

        if (handling.ReleaseAfter is not { } retryAfter)
        {
            MarkProcessed(row, now);
        }
        else if (row.ProcessedAt is null && row.LockedBy == instanceId)
        {
            // Nothing reached Acme this time.
            row.FirstSentAt = submission.FirstSentBefore;
            Release(row, now + DispatchScheduleHelper.ReleaseDelay(submission.ClaimCount, retryAfter));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> ReleaseAfterErrorAsync(
        Guid rowId, Exception error, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = Db(scope);
            await ConcurrencyRetryHelper.ExecuteAsync(
                db,
                async ct =>
                {
                    var row = await db.OutboxMessages.SingleAsync(m => m.Id == rowId, ct);
                    if (row.ProcessedAt is not null || row.LockedBy != instanceId)
                    {
                        return;
                    }

                    row.LastError = Truncate($"{error.GetType().Name}: {error.Message}", MaxErrorLength);
                    Release(
                        row,
                        timeProvider.GetUtcNow() + DispatchScheduleHelper.ReleaseDelay(row.ClaimCount, TimeSpan.Zero));
                    await db.SaveChangesAsync(ct);
                },
                cancellationToken);
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The lease runs out and the row is claimed again.
            LogReleaseFailed(logger, exception, rowId);
            return false;
        }
    }

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

    private static void MarkProcessed(OutboxMessage row, DateTimeOffset now)
    {
        row.ProcessedAt ??= now;
        row.LockedBy = null;
        row.LockedUntil = null;
    }

    private static void Release(OutboxMessage row, DateTimeOffset availableAt)
    {
        row.AvailableAt = availableAt;
        row.LockedBy = null;
        row.LockedUntil = null;
    }

    private static string Truncate(string value, int length) => value.Length > length ? value[..length] : value;

    [LoggerMessage(LogLevel.Warning, "Payment expired before an outcome (possibly sent: {PossiblySent})")]
    private static partial void LogExpired(ILogger logger, bool possiblySent);

    [LoggerMessage(LogLevel.Error, "Giving up on sending after {Attempts} attempts and {Claims} claims")]
    private static partial void LogExhausted(ILogger logger, int attempts, int claims);

    [LoggerMessage(LogLevel.Error, "Acme refused our credentials")]
    private static partial void LogMisconfigured(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Acme rejected the payment request as invalid")]
    private static partial void LogRejected(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Dispatch of outbox row {OutboxId} for payment {PaymentId} failed")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid outboxId, Guid paymentId);

    [LoggerMessage(LogLevel.Error, "Could not release outbox row {OutboxId}")]
    private static partial void LogReleaseFailed(ILogger logger, Exception exception, Guid outboxId);
}
