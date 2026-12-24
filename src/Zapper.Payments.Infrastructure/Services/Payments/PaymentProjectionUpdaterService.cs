using Microsoft.EntityFrameworkCore;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Payments;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Payments;

/// <summary>
/// Appends new events and re-derives the payment from all of them. It owns no transaction and does not save:
/// call it inside <see cref="ConcurrencyRetryHelper"/>, then save.
/// </summary>
internal sealed class PaymentProjectionUpdaterService(PaymentsDbContext db, TimeProvider timeProvider) : IPaymentProjectionUpdaterService
{
    private static readonly TimeSpan FirstQueryDelay = TimeSpan.FromSeconds(10);

    public async Task ApplyAsync(
        Payment payment,
        IReadOnlyCollection<PaymentEvent> newEvents,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(newEvents);

        var now = timeProvider.GetUtcNow();
        var events = await db.PaymentEvents
            .AsNoTracking()
            .Where(e => e.PaymentId == payment.Id)
            .ToListAsync(cancellationToken);

        // Added earlier in this unit and not saved yet, so the query above cannot see them.
        events.AddRange(db.PaymentEvents.Local
            .Where(e => e.PaymentId == payment.Id && db.Entry(e).State == EntityState.Added));

        var keys = events.Select(e => e.SourceEventKey).ToHashSet(StringComparer.Ordinal);

        foreach (var newEvent in newEvents)
        {
            if (!keys.Add(newEvent.SourceEventKey))
            {
                continue;
            }

            newEvent.Id = Guid.CreateVersion7();
            newEvent.PaymentId = payment.Id;
            newEvent.RecordedAt = now;
            db.PaymentEvents.Add(newEvent);
            events.Add(newEvent);
        }

        var projection = PaymentStateMachine.Derive(events, payment.Amount);

        payment.Status = projection.Status;
        payment.AuthorisedAmount = projection.AuthorisedAmount;
        payment.RefundedAmount = projection.RefundedAmount;
        payment.ReversedAmount = projection.ReversedAmount;
        payment.ResponseCode = projection.ResponseCode;
        payment.ResponseSource = projection.ResponseSource;
        payment.ClientMessage = projection.ClientMessage;
        payment.AuthCode = projection.AuthCode;
        payment.ReconId = projection.ReconId;
        payment.AcmeTransactionAt = projection.AcmeTransactionAt;
        payment.OutcomeAt = projection.OutcomeAt;
        payment.Retryable = projection.Retryable;
        payment.RequiresAttention = projection.RequiresAttention;
        payment.AttentionReasons = projection.AttentionReasons;

        var needsQuery = projection.Status == PaymentStatus.Unknown
            || (projection.Status == PaymentStatus.Approved && projection.AuthorisedAmount is null);

        if (needsQuery)
        {
            payment.NextReconcileAt ??= now + FirstQueryDelay;
        }

        payment.UpdatedAt = now;
    }
}
