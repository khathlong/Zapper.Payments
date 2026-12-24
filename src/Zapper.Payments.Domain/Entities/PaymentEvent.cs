using Zapper.Payments.Domain.Enums;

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
    public long? AuthorisedAmount { get; set; }
    public string? ResponseSource { get; set; }
    public string? ClientMessage { get; set; }
    public string? AuthCode { get; set; }
    public string? ReconId { get; set; }
    public DateTimeOffset? AcmeTransactionAt { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
