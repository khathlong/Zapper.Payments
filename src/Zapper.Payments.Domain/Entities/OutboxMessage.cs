using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Domain.Entities;

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public OutboxMessageType Type { get; set; }
    public string Payload { get; set; } = string.Empty;
    public string? TraceParent { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset AvailableAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public int ClaimCount { get; set; }
    public DateTimeOffset? FirstSentAt { get; set; }
    public string? LockedBy { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? LastError { get; set; }
    public uint Version { get; set; }
}
