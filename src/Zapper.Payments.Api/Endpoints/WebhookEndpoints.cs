using Microsoft.AspNetCore.Mvc;

namespace Zapper.Payments.Api.Endpoints;

public static class WebhookEndpoints
{
    public const int MaxBodyBytes = 64 * 1024;

    public static IEndpointRouteBuilder MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        // POST /webhooks/acme/advice and /webhooks/acme/transaction-status arrive with their specs.
        app.MapGroup("/webhooks/acme")
            .WithTags("Webhooks")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        return app;
    }
}
