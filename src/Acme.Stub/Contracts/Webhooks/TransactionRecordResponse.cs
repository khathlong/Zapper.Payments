namespace Acme.Stub.Contracts.Webhooks;

/// <summary>Demo control, not part of Acme.</summary>
/// <param name="Outcome">The recorded response code, or null when nothing was recorded.</param>
public sealed record TransactionRecordResponse(
    string TransactionId,
    int Submissions,
    bool Charged,
    string? Outcome,
    string? ReconId,
    int AdviceDeliveries);
