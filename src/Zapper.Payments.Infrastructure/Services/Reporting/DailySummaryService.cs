using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Zapper.Payments.Application.Interfaces.Reporting;
using Zapper.Payments.Application.Models.Reporting;
using Zapper.Payments.Infrastructure.Models.Reporting;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Reporting;

/// <summary>Runs the one summary query, which is also the file a reviewer runs in <c>psql</c>.</summary>
public sealed partial class DailySummaryService(
    PaymentsDbContext db,
    TimeProvider timeProvider,
    ILogger<DailySummaryService> logger) : IDailySummaryService
{
    private const string TimeZoneName = "SAST (UTC+02:00)";
    private const string ResourceName = "DailySummary.sql";
    private const string PsqlVariable = ":'report_date'";
    private const string Parameter = "report_date";

    public static string Query { get; } = ToParameterisedSql(ReadEmbeddedFile());

    /// <summary>Swaps the <c>psql</c> variable for a command parameter; the date never enters the SQL text.</summary>
    public static string ToParameterisedSql(string psqlScript)
    {
        ArgumentNullException.ThrowIfNull(psqlScript);
        return psqlScript.Replace(PsqlVariable, "@" + Parameter, StringComparison.Ordinal);
    }

    public async Task<DailySummaryResponse> GetAsync(DateOnly reportDate, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        using var activity = Telemetry.ActivitySource.StartActivity("reports.daily_summary");
        activity?.SetTag("report.date", reportDate);

        var rows = await db.Database
            .SqlQueryRaw<DailySummaryRow>(Query, new NpgsqlParameter<DateOnly>(Parameter, reportDate))
            .ToListAsync(cancellationToken);

        activity?.SetTag("report.lines", rows.Count);
        LogSummarised(logger, reportDate, rows.Count, timeProvider.GetElapsedTime(started).TotalMilliseconds);

        return new DailySummaryResponse(reportDate, TimeZoneName, timeProvider.GetUtcNow(), [.. rows.Select(ToLine)]);
    }

    private static DailySummaryLine ToLine(DailySummaryRow row) => new(
        row.SubMerchantId,
        row.TradingName,
        row.CurrencyCode,
        row.ApprovedCount,
        row.ApprovedValue,
        row.DeclinedCount,
        row.DeclinedValue,
        row.ReversalCount,
        row.ReversalValue,
        row.RefundCount,
        row.RefundValue,
        row.NetValue,
        row.UnresolvedCount,
        row.AttentionCount);

    private static string ReadEmbeddedFile()
    {
        using var stream = typeof(DailySummaryService).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [LoggerMessage(LogLevel.Information, "Daily summary for {ReportDate}: {LineCount} lines in {DurationMs} ms")]
    private static partial void LogSummarised(ILogger logger, DateOnly reportDate, int lineCount, double durationMs);
}
