namespace Acme.Stub.Contracts.Webhooks;

/// <summary>Demo control, not part of Acme.</summary>
/// <param name="Reference">The RRN: the <c>reference</c> our API returns for a payment.</param>
public sealed record TriggerStatusRequest(
    string? Reference, string? Type, long? Amount, bool? Approved, string? TransactionUuid);
