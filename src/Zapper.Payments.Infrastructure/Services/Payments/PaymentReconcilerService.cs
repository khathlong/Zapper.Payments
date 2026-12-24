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
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Payments;

/// <summary>Asks Acme what happened to unsettled payments. It only queries; it never submits.</summary>
internal sealed partial class PaymentReconcilerService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<PaymentReconcilerService> logger) : IPaymentReconcilerService
{
    public async Task<ReconcileBatchResult> ReconcileBatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        var claimed = await ClaimAsync(batchSize, cancellationToken);
        var resolved = await Task.WhenAll(claimed.Select(id => HandleAsync(id, cancellationToken)));
        await RecordGaugesAsync(cancellationToken);
        return new ReconcileBatchResult(claimed.Count, resolved.Count(r => r));
    }

    private async Task<List<Guid>> ClaimAsync(int batchSize, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = Db(scope);

        return await ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var stuckBefore = now - DispatchConstants.StuckAfter;
                var due = await db.Payments
                    .FromSql($"""
                        SELECT p.*, p.xmin FROM payments AS p
                        WHERE (p.status = 'Unknown' AND p.next_reconcile_at <= {now})
                           OR (p.status = 'Submitted' AND p.last_sent_at < {stuckBefore}
                               AND (p.next_reconcile_at IS NULL OR p.next_reconcile_at <= {now}))
                           OR (p.status IN ('Approved', 'PartiallyRefunded', 'Refunded', 'Reversed')
                               AND p.authorised_amount IS NULL AND p.next_reconcile_at <= {now})
                        ORDER BY coalesce(p.next_reconcile_at, p.last_sent_at)
                        LIMIT {batchSize}
                        FOR UPDATE SKIP LOCKED
                        """)
                    .ToListAsync(ct);

                foreach (var payment in due)
                {
                    payment.NextReconcileAt = now + DispatchConstants.QueryClaim;
                    payment.ReconcileAttempts++;
                }

                await db.SaveChangesAsync(ct);
                return due.ConvertAll(p => p.Id);
            },
            cancellationToken);
    }

    /// <summary>True when the query settled the payment.</summary>
    private async Task<bool> HandleAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.ActivitySource.StartActivity("reconciler.query");
        activity?.SetTag("payment.id", paymentId);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = Db(scope);
            var updater = scope.ServiceProvider.GetRequiredService<IPaymentProjectionUpdaterService>();
            var queried = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId, cancellationToken);
            using var logScope = logger.BeginPaymentScope(queried);

            var client = scope.ServiceProvider.GetRequiredService<IAcmeClientService>();
            var outcome = await client.QueryTransactionAsync(queried, cancellationToken);

            var name = outcome.Value!.GetType().Name;
            activity?.SetTag("outcome", name);
            if (outcome.Value is Misconfigured)
            {
                Telemetry.AcmeMisconfigured.Add(1);
                LogMisconfigured(logger);
            }

            var resolution = await ConcurrencyRetryHelper.ExecuteAsync(
                db, ct => ApplyAsync(db, updater, paymentId, outcome, ct), cancellationToken);
            if (resolution is null)
            {
                return false;
            }

            // Counted here: the unit above can run more than once.
            Telemetry.ReconcilerResolved.Add(1, new KeyValuePair<string, object?>("outcome", resolution));
            if (resolution == nameof(NotFound))
            {
                Telemetry.ReconcilerNotReceived.Add(1);
                LogNotReceived(logger);
            }

            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The claim already put the payment back for a later sweep.
            LogFailed(logger, exception, paymentId);
            return false;
        }
    }

    /// <summary>Applies what the query found. Returns the outcome's name if it settled the payment.</summary>
    private async Task<string?> ApplyAsync(
        PaymentsDbContext db,
        IPaymentProjectionUpdaterService updater,
        Guid paymentId,
        GatewayOutcome outcome,
        CancellationToken cancellationToken)
    {
        var payment = await db.Payments.SingleAsync(p => p.Id == paymentId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var events = new List<PaymentEvent>();
        var lastSent = payment.LastSentAt ?? payment.CreatedAt;

        if (OutcomeEventHelper.ForQuery(outcome, now) is { } found)
        {
            events.Add(found);
        }
        else if (outcome.Value is NotFound
            // An approved payment was evidently received, whatever the query says.
            && payment.Status is PaymentStatus.Unknown or PaymentStatus.Submitted
            && now - lastSent > DispatchConstants.NotFoundGrace)
        {
            events.Add(OutcomeEventHelper.Failed("not-received", now));
        }

        if (events.Count > 0)
        {
            await updater.ApplyAsync(payment, events, cancellationToken);
        }

        var unsettled = IsUnsettled(payment);
        var delay = DispatchScheduleHelper.QueryDelay(payment.ReconcileAttempts);
        if (unsettled)
        {
            var firstSent = await db.OutboxMessages
                .Where(m => m.PaymentId == paymentId)
                .Select(m => m.FirstSentAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (now - (firstSent ?? lastSent) > DispatchConstants.UnresolvedAfter)
            {
                await updater.ApplyAsync(
                    payment, [OutcomeEventHelper.Anomaly("unresolved-24h", now)], cancellationToken);
                delay = DispatchScheduleHelper.QueryDelay(int.MaxValue);
            }
        }

        payment.NextReconcileAt = now + delay;
        payment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return unsettled ? null : outcome.Value!.GetType().Name;
    }

    // No outcome yet, or an approval whose authorised amount is still unconfirmed.
    private static bool IsUnsettled(Payment payment) => payment.Status switch
    {
        PaymentStatus.Pending or PaymentStatus.Submitted or PaymentStatus.Unknown => true,
        PaymentStatus.Declined or PaymentStatus.Failed => false,
        _ => payment.AuthorisedAmount is null,
    };

    private async Task RecordGaugesAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = Db(scope);
        var now = timeProvider.GetUtcNow();
        var unknown = db.Payments.Where(p => p.Status == PaymentStatus.Unknown);

        Telemetry.PaymentsUnknown.Record(await unknown.LongCountAsync(cancellationToken));
        Telemetry.PaymentsUnknownOldestAge.Record(
            Age(await unknown.MinAsync(p => (DateTimeOffset?)p.CreatedAt, cancellationToken), now));
        Telemetry.PaymentsSubmittedOldestAge.Record(Age(
            await db.Payments
                .Where(p => p.Status == PaymentStatus.Submitted)
                .MinAsync(p => (DateTimeOffset?)p.CreatedAt, cancellationToken),
            now));
    }

    private static double Age(DateTimeOffset? since, DateTimeOffset now) =>
        since is { } at ? (now - at).TotalSeconds : 0;

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

    [LoggerMessage(LogLevel.Warning, "Acme never received the payment")]
    private static partial void LogNotReceived(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Acme refused our credentials")]
    private static partial void LogMisconfigured(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Reconciling payment {PaymentId} failed")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid paymentId);
}
