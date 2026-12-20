using Acme.Stub.Contracts;

namespace Acme.Stub.Scenarios;

public static class ControlEndpoints
{
    /// <summary>Demo controls. The RRN is not checked, so anomalies can be provoked deliberately.</summary>
    public static void MapControlEndpoints(this IEndpointRouteBuilder app) =>
        app.MapPost("/_stub/transaction-status", TriggerAsync);

    private static async Task<IResult> TriggerAsync(
        TriggerStatusRequest trigger,
        WebhookSender webhooks,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var type = trigger.Type ?? "Refund";
        if (trigger.Rrn is not { Length: > 0 } || trigger.Amount is not > 0 || type is not ("Refund" or "Reversal"))
        {
            return Results.Problem("Provide rrn, a positive amount and type Refund or Reversal.", statusCode: 400);
        }

        // Passing the same transactionUuid again simulates a redelivery.
        var uuid = trigger.TransactionUuid ?? Guid.NewGuid().ToString();
        var delivered = await webhooks.SendStatusAsync(
            new TransactionStatusRequest(
                uuid, type, AcmeWire.Timestamp(timeProvider.GetUtcNow()), trigger.Rrn, trigger.Amount.Value,
                "ZAR", "00", IsApproved: true),
            cancellationToken);

        return Results.Ok(new TriggerStatusResponse(uuid, delivered));
    }
}
