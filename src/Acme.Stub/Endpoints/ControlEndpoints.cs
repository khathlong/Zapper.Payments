using Acme.Stub.Contracts.Webhooks;
using Acme.Stub.Helpers;
using Acme.Stub.Interfaces;
using Acme.Stub.Services;

namespace Acme.Stub.Endpoints;

public static class ControlEndpoints
{
    /// <summary>Demo controls. The RRN is not checked, so anomalies can be provoked deliberately.</summary>
    public static void MapControlEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/_stub/transactions/{transactionId}", Record);
        app.MapPost("/_stub/transaction-status", TriggerAsync);
    }

    private static IResult Record(string transactionId, ITransactionStoreService store)
    {
        var outcome = store.Find(transactionId, null)?.Outcome;
        var (submissions, adviceDeliveries) = store.Counts(transactionId);

        return Results.Ok(new TransactionRecordResponse(
            transactionId,
            submissions,
            outcome?.ResponseDetail.Code == "00",
            outcome?.ResponseDetail.Code,
            outcome?.ReconID,
            adviceDeliveries));
    }

    private static async Task<IResult> TriggerAsync(
        TriggerStatusRequest trigger,
        IStatusEventStoreService events,
        IWebhookSenderService webhooks,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var type = trigger.Type ?? "Refund";
        if (trigger.Reference is not { Length: > 0 } || trigger.Amount is not > 0 || type is not ("Refund" or "Reversal"))
        {
            return Results.Problem("Provide reference, a positive amount and type Refund or Reversal.", statusCode: 400);
        }

        var approved = trigger.Approved ?? true;

        // A transactionUuid sent before repeats that event exactly, as a redelivery.
        var status = events.GetOrAdd(new TransactionStatusRequest(
            trigger.TransactionUuid ?? Guid.NewGuid().ToString(),
            type,
            AcmeWireHelper.Timestamp(timeProvider.GetUtcNow()),
            trigger.Reference,
            trigger.Amount.Value,
            "ZAR",
            approved ? "00" : "05",
            approved,
            AcmeWireHelper.StubVersion));
        var delivered = await webhooks.SendStatusAsync(status, cancellationToken);

        return Results.Ok(new TriggerStatusResponse(status.TransactionUuid, delivered));
    }
}
