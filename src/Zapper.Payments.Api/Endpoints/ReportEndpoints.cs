namespace Zapper.Payments.Api.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        // GET /reports/daily-summary?date=YYYY-MM-DD arrives with its spec.
        app.MapGroup("/reports").WithTags("Reports");
        return app;
    }
}
