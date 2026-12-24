namespace Zapper.Payments.Application.Models.Payments;

/// <param name="Claimed">Payments queried in this batch.</param>
/// <param name="Resolved">Payments that reached an outcome.</param>
public sealed record ReconcileBatchResult(int Claimed, int Resolved);
