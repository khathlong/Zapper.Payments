namespace Zapper.Payments.Application.Models.Reporting;

public sealed record DailySummaryResponse(
    DateOnly Date,
    string TimeZone,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<DailySummaryLine> Lines);
