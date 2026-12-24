namespace Zapper.Payments.Infrastructure.Models.Reporting;

/// <summary>One row of <c>docs/sql/daily-summary.sql</c>.</summary>
internal sealed record DailySummaryRow(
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
