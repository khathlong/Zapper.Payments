namespace Zapper.Payments.Application.Models.Reporting;

/// <summary>One sub-merchant and currency. Values are in minor units.</summary>
public sealed record DailySummaryLine(
    string SubMerchantId,
    string TradingName,
    string CurrencyCode,
    int ApprovedCount,
    long ApprovedValue,
    int DeclinedCount,
    long DeclinedValue,
    int ReversalCount,
    long ReversalValue,
    int RefundCount,
    long RefundValue,
    long NetValue,
    int UnresolvedCount,
    int AttentionCount);
