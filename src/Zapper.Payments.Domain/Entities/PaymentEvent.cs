namespace Zapper.Payments.Domain.Entities;

public sealed class PaymentEvent
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public PaymentEventType EventType { get; set; }
    public PaymentEventSource Source { get; set; }
    public string SourceEventKey { get; set; } = string.Empty;
    public long? Amount { get; set; }
    public string? ResponseCode { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
