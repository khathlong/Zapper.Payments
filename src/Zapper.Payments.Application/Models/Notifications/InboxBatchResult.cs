namespace Zapper.Payments.Application.Models.Notifications;

/// <param name="Claimed">Rows claimed in this batch.</param>
/// <param name="Processed">Rows whose notification was applied to a payment.</param>
public sealed record InboxBatchResult(int Claimed, int Processed);
