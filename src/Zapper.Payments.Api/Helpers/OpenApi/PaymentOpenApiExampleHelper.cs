using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Zapper.Payments.Application.Constants;

namespace Zapper.Payments.Api.Helpers.OpenApi;

/// <summary>Response examples shown in Scalar.</summary>
internal static class PaymentOpenApiExampleHelper
{
    private const string Accepted = """
        {
          "appPaymentId": "app-7f3c9e1a", "reference": "ZP0000000042", "status": "Processing",
          "amount": 1999, "authorisedAmount": null, "refundedAmount": 0, "currencyCode": "ZAR",
          "message": null, "retryable": false,
          "createdAt": "2026-12-21T10:15:00.123+00:00", "updatedAt": "2026-12-21T10:15:00.123+00:00"
        }
        """;

    private const string Replayed = """
        {
          "appPaymentId": "app-7f3c9e1a", "reference": "ZP0000000042", "status": "Approved",
          "amount": 1999, "authorisedAmount": 1999, "refundedAmount": 0, "currencyCode": "ZAR",
          "message": "Approved.", "retryable": false,
          "createdAt": "2026-12-21T10:15:00.123+00:00", "updatedAt": "2026-12-21T10:15:01.004+00:00"
        }
        """;

    public static Task AddSubmissionExamplesAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        SetExample(operation, "202", JsonNode.Parse(Accepted)!);
        SetExample(operation, "200", JsonNode.Parse(Replayed)!);
        SetExample(operation, "409", Problem(
            409, ProblemTypes.IdempotencyConflict, "The app payment ID was already used for a different request."));
        SetExample(operation, "422", Problem(422, ProblemTypes.UnknownCustomer, "The customer has no active card."));
        return Task.CompletedTask;
    }

    private static JsonObject Problem(int status, string type, string title) => new()
    {
        ["type"] = type,
        ["title"] = title,
        ["status"] = status,
        ["traceId"] = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
        ["appPaymentId"] = "app-7f3c9e1a",
    };

    private static void SetExample(OpenApiOperation operation, string status, JsonNode example)
    {
        if (operation.Responses?.TryGetValue(status, out var response) == true && response.Content is { } content)
        {
            foreach (var media in content.Values.OfType<OpenApiMediaType>())
            {
                media.Example = example;
            }
        }
    }
}
