using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Application.Models.Seeding;

/// <param name="Type">Approved, Declined, Refunded or Reversed.</param>
/// <param name="Amount">The authorised, refunded or reversed amount in minor units; null for a decline.</param>
public sealed record HistoricPaymentEventSeed(
    PaymentEventType Type,
    DateTimeOffset OccurredAt,
    long? Amount = null,
    string? ResponseCode = null,
    string? ClientMessage = null);
