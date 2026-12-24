namespace Acme.Stub.Contracts.Webhooks;

public sealed record TriggerStatusResponse(string TransactionUuid, bool Delivered);
