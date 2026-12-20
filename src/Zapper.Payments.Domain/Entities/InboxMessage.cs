namespace Zapper.Payments.Domain.Entities;

public sealed class InboxMessage
{
    public Guid Id { get; set; }
    public InboxSource Source { get; set; }
    public string DedupeKey { get; set; } = string.Empty;
    public string RawBody { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; set; }
    public InboxStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? LastError { get; set; }
    public string? TraceParent { get; set; }
    public uint Version { get; set; }
}
