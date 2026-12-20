namespace Zapper.Payments.Api.Contracts;

public sealed record DailySummaryResponse(DateOnly Date, IReadOnlyList<DailySummaryLine> Lines);
