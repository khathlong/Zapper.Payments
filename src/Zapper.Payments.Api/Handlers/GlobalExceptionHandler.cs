using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Zapper.Payments.Api.Helpers;
using Zapper.Payments.Application.Constants;
using Zapper.Payments.Application.Exceptions.Common;
using Zapper.Payments.Application.Exceptions.Notifications;
using Zapper.Payments.Application.Exceptions.Payments;

namespace Zapper.Payments.Api.Handlers;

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

        var (status, type, title) = exception switch
        {
            ConcurrencyConflictException => (
                StatusCodes.Status409Conflict,
                ProblemTypes.ConcurrencyConflict,
                "The resource was changed concurrently."),
            DuplicatePaymentConflictException => (
                StatusCodes.Status409Conflict,
                ProblemTypes.IdempotencyConflict,
                "The app payment ID was already used for a different request."),
            UnknownCustomerException => (
                StatusCodes.Status422UnprocessableEntity,
                ProblemTypes.UnknownCustomer,
                "The customer has no active card."),
            UnknownSubMerchantException => (
                StatusCodes.Status422UnprocessableEntity,
                ProblemTypes.UnknownSubMerchant,
                "The sub-merchant does not exist."),
            PaymentNotFoundException => (
                StatusCodes.Status404NotFound,
                ProblemTypes.PaymentNotFound,
                "The payment was not found."),
            WebhookInboxUnavailableException => (
                StatusCodes.Status503ServiceUnavailable,
                (string?)null,
                "The notification could not be stored; send it again."),
            BadHttpRequestException badRequest => (badRequest.StatusCode, (string?)null, "The request could not be read."),
            _ => (StatusCodes.Status500InternalServerError, (string?)null, "An unexpected error occurred."),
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
            ProblemDetails = new ProblemDetails { Status = status, Type = type, Title = title },
        });
    }

    [LoggerMessage(LogLevel.Error, "Unhandled exception on {Method} {Path} (appPaymentId: {AppPaymentId})")]
    private static partial void LogUnhandled(
        ILogger logger, Exception exception, string method, string? path, string? appPaymentId);

    [LoggerMessage(LogLevel.Warning, "Request failed with {Status} on {Method} {Path} (appPaymentId: {AppPaymentId}): {Reason}")]
    private static partial void LogRejected(
        ILogger logger, int status, string method, string? path, string? appPaymentId, string reason);
}
