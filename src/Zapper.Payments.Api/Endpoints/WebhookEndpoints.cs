using System.Diagnostics;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Zapper.Payments.Api.Constants;
using Zapper.Payments.Api.Interfaces.Security;
using Zapper.Payments.Api.Services.Security;
using Zapper.Payments.Application.Enums.Notifications;
using Zapper.Payments.Application.Interfaces.Notifications;
using Zapper.Payments.Infrastructure.Observability;

namespace Zapper.Payments.Api.Endpoints;

/// <summary>Authenticates a notification over its raw bytes and stores it. The Worker reads and applies it.</summary>
public static partial class WebhookEndpoints
{
    private const string LogCategory = "Zapper.Payments.Api.Webhooks";

    public static IEndpointRouteBuilder MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/webhooks/acme")
            .WithTags("Webhooks")
            .WithMetadata(new RequestSizeLimitAttribute(WebhookConstants.MaxBodyBytes))
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/advice", ReceiveAdviceAsync)
            .WithSummary("Payment Advice from the Acme gateway (HTTP Basic).");
        group.MapPost("/transaction-status", ReceiveTransactionStatusAsync)
            .WithSummary("Reversals and refunds from Acme Switch (x-signature).");
        return app;
    }

    private static async Task<Results<Ok, ProblemHttpResult>> ReceiveAdviceAsync(
        HttpContext context,
        IBasicAuthVerifierService verifier,
        IWebhookInboxService inbox,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var body = await ReadRawAsync(context.Request, cancellationToken);
        if (!verifier.IsValid(context.Request.Headers.Authorization))
        {
            return Refuse(context, loggers, "advice");
        }

        await inbox.StoreAsync(WebhookSource.PaymentAdvice, body, Activity.Current?.Id, cancellationToken);
        return TypedResults.Ok();
    }

    private static async Task<Results<Ok, ProblemHttpResult>> ReceiveTransactionStatusAsync(
        HttpContext context,
        IHmacSignatureVerifierService verifier,
        IWebhookInboxService inbox,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var body = await ReadRawAsync(context.Request, cancellationToken);
        if (!verifier.IsValid(body.Span, context.Request.Headers["x-signature"]))
        {
            return Refuse(context, loggers, "transaction-status");
        }

        await inbox.StoreAsync(WebhookSource.TransactionStatus, body, Activity.Current?.Id, cancellationToken);
        return TypedResults.Ok();
    }

    // The signature covers these exact bytes, so nothing may read or rewrite the body first.
    private static async Task<ReadOnlyMemory<byte>> ReadRawAsync(
        HttpRequest request, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static ProblemHttpResult Refuse(HttpContext context, ILoggerFactory loggers, string endpoint)
    {
        Telemetry.WebhookAuthFailures.Add(1, new KeyValuePair<string, object?>("endpoint", endpoint));
        LogRefused(loggers.CreateLogger(LogCategory), context.Connection.RemoteIpAddress?.ToString());
        return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);
    }

    [LoggerMessage(LogLevel.Warning, "Refused an unauthenticated webhook from {RemoteAddress}")]
    private static partial void LogRefused(ILogger logger, string? remoteAddress);
}
