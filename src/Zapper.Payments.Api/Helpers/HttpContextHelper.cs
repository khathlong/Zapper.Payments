using Zapper.Payments.Api.Constants;

namespace Zapper.Payments.Api.Helpers;

public static class HttpContextHelper
{
    /// <summary>From the route, or from <see cref="HttpContext.Items"/> when a handler has put it there.</summary>
    public static string? GetAppPaymentId(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        return httpContext.Request.RouteValues[ProblemDetailsConstants.AppPaymentIdKey] as string
            ?? httpContext.Items[ProblemDetailsConstants.AppPaymentIdKey] as string;
    }
}
