using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Zapper.Payments.Api.Helpers.OpenApi;

/// <summary>Response example shown in Scalar.</summary>
internal static class ReportOpenApiExampleHelper
{
    private const string DailySummary = """
        {
          "date": "2026-12-20", "timeZone": "SAST (UTC+02:00)", "generatedAt": "2026-12-21T14:02:11.120+00:00",
          "lines": [
            {
              "subMerchantId": "ZAP0004182", "tradingName": "Cafe del Sol", "currencyCode": "ZAR",
              "approvedCount": 12, "approvedValue": 48250, "declinedCount": 2, "declinedValue": 7999,
              "reversalCount": 1, "reversalValue": 1999, "refundCount": 1, "refundValue": 500,
              "netValue": 45751, "unresolvedCount": 0, "attentionCount": 0
            }
          ]
        }
        """;

    public static Task AddDailySummaryExampleAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (operation.Responses?.TryGetValue("200", out var response) == true && response.Content is { } content)
        {
            foreach (var media in content.Values.OfType<OpenApiMediaType>())
            {
                media.Example = JsonNode.Parse(DailySummary);
            }
        }

        return Task.CompletedTask;
    }
}
