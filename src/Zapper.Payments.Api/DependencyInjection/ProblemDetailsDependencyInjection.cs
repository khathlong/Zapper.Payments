using System.Diagnostics;
using Zapper.Payments.Api.Constants;
using Zapper.Payments.Api.Helpers;

namespace Zapper.Payments.Api.DependencyInjection;

public static class ProblemDetailsDependencyInjection
{
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var httpContext = context.HttpContext;
            context.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

            if (httpContext.GetAppPaymentId() is { } appPaymentId)
            {
                context.ProblemDetails.Extensions[ProblemDetailsConstants.AppPaymentIdKey] = appPaymentId;
            }
        });
}
