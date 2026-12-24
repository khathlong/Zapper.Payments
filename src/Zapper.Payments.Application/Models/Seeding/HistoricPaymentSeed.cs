namespace Zapper.Payments.Application.Models.Seeding;

/// <param name="Events">What happened after submission, in order; the first is the bank's decision.</param>
public sealed record HistoricPaymentSeed(
    string AppPaymentId,
    string CustomerId,
    string SubMerchantId,
    long Amount,
    IReadOnlyList<HistoricPaymentEventSeed> Events);
