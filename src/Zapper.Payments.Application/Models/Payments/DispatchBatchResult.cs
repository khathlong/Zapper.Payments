namespace Zapper.Payments.Application.Models.Payments;

/// <param name="Claimed">Rows claimed; a full batch means more may be waiting.</param>
/// <param name="FinishedAt">When each row was marked processed or released.</param>
public sealed record DispatchBatchResult(int Claimed, IReadOnlyCollection<DateTimeOffset> FinishedAt);
