using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Domain.Entities;

public sealed class InboxMessage
{
    public Guid Id { get; set; }
    public InboxSource Source { get; set; }
    public string DedupeKey { get; set; } = string.Empty;
    public string RawBody { get; set; } = string.Empty;
    public string BodyEncoding { get; set; } = "utf8";
    public DateTimeOffset ReceivedAt { get; set; }
    public InboxStatus Status { get; set; }
    public DateTimeOffset AvailableAt { get; set; }
    public string? LockedBy { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public int NotFoundAttempts { get; set; }
    public int FailureCount { get; set; }
    public string? ParkedReason { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? LastError { get; set; }
    public string? TraceParent { get; set; }
    public uint Version { get; set; }
}
