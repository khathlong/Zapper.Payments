using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Zapper.Payments.Api.Helpers.OpenApi;
using Zapper.Payments.Application.Interfaces.Reporting;
using Zapper.Payments.Application.Models.Reporting;

namespace Zapper.Payments.Api.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/reports").WithTags("Reports")
            .MapGet("/daily-summary", GetDailySummaryAsync)
            .WithSummary("Settlement summary for one SAST day (date=YYYY-MM-DD)")
            .ProducesValidationProblem()
            .AddOpenApiOperationTransformer(ReportOpenApiExampleHelper.AddDailySummaryExampleAsync);
        return app;
    }

    // Taken as text so that a missing or malformed date is reported against its field.
    private static async Task<Results<Ok<DailySummaryResponse>, ValidationProblem>> GetDailySummaryAsync(
        string? date,
        IDailySummaryService reports,
        CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["date"] = ["A date in the form YYYY-MM-DD is required."],
            });
        }

        return TypedResults.Ok(await reports.GetAsync(day, cancellationToken));
    }
}
