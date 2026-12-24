using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zapper.Payments.Application.Interfaces.Notifications;
using Zapper.Payments.Application.Models.Notifications;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Helpers.Notifications;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Models.Acme;
using Zapper.Payments.Infrastructure.Models.Notifications;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Options;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Infrastructure.Services.Payments;

namespace Zapper.Payments.Infrastructure.Services.Notifications;

/// <summary>
/// Applies stored notifications to their payments. The payment's event and the row's status commit together, and a
/// row that cannot be applied is retried and then parked, never dropped.
/// </summary>
internal sealed partial class InboxProcessorService(
    IServiceScopeFactory scopeFactory,
    IOptions<AcmeClientOptions> options,
    TimeProvider timeProvider,
    ILogger<InboxProcessorService> logger) : IInboxProcessorService
{
    private const int MaxErrorLength = 2000;

    private readonly string instanceId = Guid.CreateVersion7().ToString("N");

    public async Task<InboxBatchResult> ProcessBatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        var claimed = await ClaimAsync(batchSize, cancellationToken);
        var processed = 0;

        // Oldest first, one at a time: two rows of one payment would only conflict with each other.
        foreach (var row in claimed)
        {
            if (await HandleAsync(row, cancellationToken))
            {
                processed++;
            }
        }

        return new InboxBatchResult(claimed.Count, processed);
    }

    private async Task<List<InboxMessage>> ClaimAsync(int batchSize, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = Db(scope);

        // Read first: a failure after the claim would strand the claimed rows until their lease ran out.
        await RecordGaugesAsync(db, cancellationToken);

        return await ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var due = await db.InboxMessages
                    .FromSql($"""
                        SELECT i.*, i.xmin FROM inbox_messages AS i
                        WHERE i.status = 'Pending' AND i.available_at <= {now}
                          AND (i.locked_until IS NULL OR i.locked_until < {now})
                        ORDER BY i.received_at
                        LIMIT {batchSize}
                        FOR UPDATE SKIP LOCKED
                        """)
                    .ToListAsync(ct);

                foreach (var row in due)
                {
                    row.LockedBy = instanceId;
                    row.LockedUntil = now + InboxConstants.Lease;
                }

                await db.SaveChangesAsync(ct);
                return due.OrderBy(m => m.ReceivedAt).ToList();
            },
            cancellationToken);
    }

    /// <summary>True when the notification was applied.</summary>
    private async Task<bool> HandleAsync(InboxMessage claimed, CancellationToken cancellationToken)
    {
        // The stored trace parent joins this to the request that received the notification.
        ActivityContext.TryParse(claimed.TraceParent, null, out var parent);
        using var activity = Telemetry.ActivitySource.StartActivity("inbox.process", ActivityKind.Consumer, parent);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = Db(scope);
            var updater = scope.ServiceProvider.GetRequiredService<IPaymentProjectionUpdaterService>();
            var result = await ConcurrencyRetryHelper.ExecuteAsync(
                db, ct => ApplyAsync(db, updater, claimed.Id, ct), cancellationToken);

            Report(claimed, result, activity);
            return result.Outcome == "processed";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cut off by shutdown: the lease runs out and the row is handled again.
            return false;
        }
        catch (Exception exception)
        {
            LogFailed(logger, exception, claimed.Id);
            await RecordFailureAsync(claimed, exception, cancellationToken);
            return false;
        }
    }

    private async Task<InboxRowResult> ApplyAsync(
        PaymentsDbContext db, IPaymentProjectionUpdaterService updater, Guid rowId, CancellationToken cancellationToken)
    {
        var row = await db.InboxMessages.SingleAsync(m => m.Id == rowId, cancellationToken);
        if (row.Status != InboxStatus.Pending || row.LockedBy != instanceId)
        {
            return new InboxRowResult("skipped");
        }

        var now = timeProvider.GetUtcNow();
        var mapped = AcmeNotificationHelper.Map(row.Source, row.DedupeKey, row.RawBody, row.ReceivedAt);
        InboxRowResult result;

        if (mapped is null)
        {
            result = Park(row, "unparseable");
        }
        else if (row.Source == InboxSource.PaymentAdvice
            && !string.Equals(mapped.MerchantId, options.Value.MerchantId, StringComparison.OrdinalIgnoreCase))
        {
            result = Park(row, "merchant-mismatch");
        }
        else if (await FindAsync(db, mapped, cancellationToken) is not { } payment)
        {
            if (now - row.ReceivedAt > InboxConstants.NotFoundLimit)
            {
                result = Park(row, "payment-not-found");
            }
            else
            {
                row.NotFoundAttempts++;
                row.AvailableAt = now + InboxScheduleHelper.RetryDelay(row.NotFoundAttempts);
                result = new InboxRowResult("rescheduled");
            }
        }
        else
        {
            var paymentEvent = CheckCurrency(mapped, payment);
            await updater.ApplyAsync(payment, [paymentEvent], cancellationToken);
            row.Status = InboxStatus.Processed;
            row.ProcessedAt = now;
            result = new InboxRowResult("processed", payment, paymentEvent.EventType);
        }

        row.LockedBy = null;
        row.LockedUntil = null;
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    // An amount in another currency must never reach a total.
    private static PaymentEvent CheckCurrency(MappedNotification mapped, Payment payment) =>
        string.IsNullOrEmpty(mapped.CurrencyCode)
        || string.Equals(mapped.CurrencyCode, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase)
            ? mapped.Event
            : new PaymentEvent
            {
                EventType = PaymentEventType.Anomaly,
                Source = mapped.Event.Source,
                SourceEventKey = mapped.Event.SourceEventKey,
                Reason = "currency-mismatch",
                OccurredAt = mapped.Event.OccurredAt,
            };

    private static Task<Payment?> FindAsync(
        PaymentsDbContext db, MappedNotification mapped, CancellationToken cancellationToken)
    {
        if (mapped.TransactionId is { } transactionId)
        {
            return db.Payments.SingleOrDefaultAsync(p => p.TransactionId == transactionId, cancellationToken);
        }

        return mapped.OrderNumber is { } orderNumber
            ? db.Payments.SingleOrDefaultAsync(p => p.OrderNumber == orderNumber, cancellationToken)
            : Task.FromResult<Payment?>(null);
    }

    private static InboxRowResult Park(InboxMessage row, string reason)
    {
        row.Status = InboxStatus.Parked;
        row.ParkedReason = reason;
        return new InboxRowResult("parked", ParkedReason: reason);
    }

    // Outside the unit of work, which can run more than once.
    private void Report(InboxMessage row, InboxRowResult result, Activity? activity)
    {
        if (result.Outcome == "skipped")
        {
            return;
        }

        Count(row.Source, result.Outcome);
        if (result.Payment is { } payment)
        {
            activity?.SetTag("payment.id", payment.Id);
            activity?.SetTag("event.type", result.EventType?.ToString());
            using var logScope = logger.BeginPaymentScope(payment);
            LogApplied(logger, row.Source, result.EventType, payment.Status);
            if (payment.RequiresAttention)
            {
                LogAttention(logger, payment.AttentionReasons);
            }
        }
        else if (result.ParkedReason is { } reason)
        {
            // A notification we never found a payment for can mean money we have not accounted for.
            var level = reason == "payment-not-found" ? LogLevel.Error : LogLevel.Warning;
            LogParked(logger, level, row.Id, reason);
        }
    }

    private async Task RecordFailureAsync(InboxMessage claimed, Exception error, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = Db(scope);
            var parked = await ConcurrencyRetryHelper.ExecuteAsync(
                db,
                async ct =>
                {
                    var row = await db.InboxMessages.SingleAsync(m => m.Id == claimed.Id, ct);
                    if (row.Status != InboxStatus.Pending || row.LockedBy != instanceId)
                    {
                        return false;
                    }

                    var description = $"{error.GetType().Name}: {error.Message}";
                    row.LastError = description.Length > MaxErrorLength ? description[..MaxErrorLength] : description;
                    row.FailureCount++;
                    row.LockedBy = null;
                    row.LockedUntil = null;
                    if (row.FailureCount >= InboxConstants.MaxFailures)
                    {
                        Park(row, "processing-failed");
                    }
                    else
                    {
                        row.AvailableAt = timeProvider.GetUtcNow() + InboxScheduleHelper.RetryDelay(row.FailureCount);
                    }

                    await db.SaveChangesAsync(ct);
                    return row.Status == InboxStatus.Parked;
                },
                cancellationToken);

            Count(claimed.Source, parked ? "parked" : "failed");
            if (parked)
            {
                LogParked(logger, LogLevel.Error, claimed.Id, "processing-failed");
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The lease runs out and the row is claimed again.
            LogReleaseFailed(logger, exception, claimed.Id);
        }
    }

    private async Task RecordGaugesAsync(PaymentsDbContext db, CancellationToken cancellationToken)
    {
        var oldest = await db.InboxMessages
            .Where(m => m.Status == InboxStatus.Pending)
            .MinAsync(m => (DateTimeOffset?)m.ReceivedAt, cancellationToken);
        Telemetry.InboxBacklogAge.Record(oldest is { } at ? (timeProvider.GetUtcNow() - at).TotalSeconds : 0);
        Telemetry.InboxParked.Record(
            await db.InboxMessages.LongCountAsync(m => m.Status == InboxStatus.Parked, cancellationToken));
    }

    private static void Count(InboxSource source, string outcome) => Telemetry.InboxProcessed.Add(
        1,
        new KeyValuePair<string, object?>("source", source.ToString()),
        new KeyValuePair<string, object?>("outcome", outcome));

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

    [LoggerMessage(LogLevel.Information, "Applied a {Source} notification as {EventType}; payment is {Status}")]
    private static partial void LogApplied(
        ILogger logger, InboxSource source, PaymentEventType? eventType, PaymentStatus status);

    [LoggerMessage(LogLevel.Warning, "Payment requires attention: {Reasons}")]
    private static partial void LogAttention(ILogger logger, string reasons);

    [LoggerMessage("Parked inbox row {InboxId}: {Reason}")]
    private static partial void LogParked(ILogger logger, LogLevel level, Guid inboxId, string reason);

    [LoggerMessage(LogLevel.Error, "Processing inbox row {InboxId} failed")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid inboxId);

    [LoggerMessage(LogLevel.Error, "Could not release inbox row {InboxId}")]
    private static partial void LogReleaseFailed(ILogger logger, Exception exception, Guid inboxId);
}
