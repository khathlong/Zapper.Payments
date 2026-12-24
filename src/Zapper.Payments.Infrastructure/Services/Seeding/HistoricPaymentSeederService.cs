using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Zapper.Payments.Application.Exceptions.Payments;
using Zapper.Payments.Application.Interfaces.Seeding;
using Zapper.Payments.Application.Models.Seeding;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Options;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Infrastructure.Services.Payments;

namespace Zapper.Payments.Infrastructure.Services.Seeding;

/// <summary>Writes a historic payment the way live ones are written. It has no outbox row, so it is never sent.</summary>
internal sealed class HistoricPaymentSeederService(
    PaymentsDbContext db,
    IPaymentProjectionUpdaterService projectionUpdater,
    IOptions<SubmissionOptions> options) : IHistoricPaymentSeederService
{
    public Task<bool> SeedAsync(HistoricPaymentSeed seed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seed);

        return ConcurrencyRetryHelper.ExecuteAsync(db, ct => CreateAsync(seed, ct), cancellationToken);
    }

    private async Task<bool> CreateAsync(HistoricPaymentSeed seed, CancellationToken cancellationToken)
    {
        if (await db.Payments.AnyAsync(p => p.AppPaymentId == seed.AppPaymentId, cancellationToken))
        {
            return false;
        }

        var cardId = await db.StoredCards
            .Where(c => c.CustomerId == seed.CustomerId && c.IsActive)
            .Select(c => (Guid?)c.Id)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnknownCustomerException();

        var createdAt = seed.Events[0].OccurredAt.ToUniversalTime();
        var payment = new Payment
        {
            Id = Guid.CreateVersion7(),
            AppPaymentId = seed.AppPaymentId,
            RequestHash = RequestHashHelper.Compute(seed.CustomerId, seed.SubMerchantId, seed.Amount),
            CustomerId = seed.CustomerId,
            SubMerchantId = seed.SubMerchantId,
            StoredCardId = cardId,
            Amount = seed.Amount,
            CurrencyCode = PaymentConstants.CurrencyCode,
            TransactionId = Guid.CreateVersion7().ToString(),
            OrderNumber = await db.NextOrderNumberAsync(cancellationToken),
            ExpiresAt = createdAt.AddSeconds(options.Value.ExpirySeconds),
            LastSentAt = createdAt,
            CreatedAt = createdAt,
        };
        db.Payments.Add(payment);

        PaymentEvent[] events =
        [
            Event(PaymentEventType.Created, PaymentEventSource.System, EventKeyHelper.Created(), createdAt),
            Event(PaymentEventType.Submitted, PaymentEventSource.System, EventKeyHelper.Submitted(1), createdAt),
            .. seed.Events.Select((e, index) => ToEvent(seed.AppPaymentId, e, index)),
        ];
        await projectionUpdater.ApplyAsync(payment, events, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static PaymentEvent ToEvent(string appPaymentId, HistoricPaymentEventSeed seed, int index)
    {
        var occurredAt = seed.OccurredAt.ToUniversalTime();

        if (seed.Type is PaymentEventType.Refunded or PaymentEventType.Reversed)
        {
            var adjustment = Event(
                seed.Type,
                PaymentEventSource.TransactionStatus,
                EventKeyHelper.TransactionStatus(FormattableString.Invariant($"{appPaymentId}-{index}")),
                occurredAt);
            adjustment.Amount = seed.Amount;
            return adjustment;
        }

        if (seed.Type is not (PaymentEventType.Approved or PaymentEventType.Declined))
        {
            throw new ArgumentException($"A historic payment cannot seed a {seed.Type} event.", nameof(seed));
        }

        var outcome = Event(seed.Type, PaymentEventSource.SyncResponse, EventKeyHelper.SyncResponse(1), occurredAt);
        outcome.ResponseCode = seed.ResponseCode;
        outcome.ResponseSource = "Acquirer";
        outcome.ClientMessage = seed.ClientMessage;
        outcome.AuthorisedAmount = seed.Amount;
        outcome.AcmeTransactionAt = occurredAt;
        return outcome;
    }

    private static PaymentEvent Event(
        PaymentEventType type, PaymentEventSource source, string key, DateTimeOffset occurredAt) =>
        new() { EventType = type, Source = source, SourceEventKey = key, OccurredAt = occurredAt };
}
