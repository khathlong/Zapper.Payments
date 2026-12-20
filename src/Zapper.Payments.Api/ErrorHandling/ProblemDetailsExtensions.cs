using System.Diagnostics;

namespace Zapper.Payments.Api.ErrorHandling;

public static class ProblemDetailsExtensions
{
    public const string AppPaymentIdKey = "appPaymentId";

    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var httpContext = context.HttpContext;
            context.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

            if (httpContext.GetAppPaymentId() is { } appPaymentId)
            {
                context.ProblemDetails.Extensions[AppPaymentIdKey] = appPaymentId;
            }
        });

    /// <summary>From the route, or from <see cref="HttpContext.Items"/> when a handler has put it there.</summary>
    public static string? GetAppPaymentId(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        return httpContext.Request.RouteValues[AppPaymentIdKey] as string
            ?? httpContext.Items[AppPaymentIdKey] as string;
    }
}
