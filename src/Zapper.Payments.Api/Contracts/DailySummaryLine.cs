namespace Zapper.Payments.Api.Contracts;

public sealed record DailySummaryLine(
    string SubMerchantId,
    string CurrencyCode,
    int ApprovedCount,
    long ApprovedAmount,
    int DeclinedCount,
    long DeclinedAmount,
    int ReversalCount,
    long ReversalAmount,
    int RefundCount,
    long RefundAmount);
