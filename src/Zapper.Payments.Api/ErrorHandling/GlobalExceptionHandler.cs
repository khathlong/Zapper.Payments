using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Zapper.Payments.Api.ErrorHandling;

/// <summary>Turns unhandled exceptions into ProblemDetails without leaking internals, logging each once.</summary>
public sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var (status, title) = exception switch
        {
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "The resource was changed concurrently."),
            BadHttpRequestException badRequest => (badRequest.StatusCode, "The request could not be read."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred."),
        };

        var method = httpContext.Request.Method;
        var path = httpContext.Request.Path.Value;
        var appPaymentId = httpContext.GetAppPaymentId();

        if (status >= StatusCodes.Status500InternalServerError)
        {
            LogUnhandled(logger, exception, method, path, appPaymentId);
        }
        else
        {
            LogRejected(logger, status, method, path, appPaymentId, exception.GetType().Name);
        }

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails { Status = status, Title = title },
        });
    }

    [LoggerMessage(LogLevel.Error, "Unhandled exception on {Method} {Path} (appPaymentId: {AppPaymentId})")]
    private static partial void LogUnhandled(
        ILogger logger, Exception exception, string method, string? path, string? appPaymentId);

    [LoggerMessage(LogLevel.Warning, "Request failed with {Status} on {Method} {Path} (appPaymentId: {AppPaymentId}): {Reason}")]
    private static partial void LogRejected(
        ILogger logger, int status, string method, string? path, string? appPaymentId, string reason);
}
