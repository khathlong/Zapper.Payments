using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Domain.Entities;

public sealed class AcmeInteraction
{
    public Guid Id { get; set; }
    public Guid? PaymentId { get; set; }
    public InteractionDirection Direction { get; set; }
    public AcmeOperation Operation { get; set; }
    public string? OurMessageId { get; set; }
    public string? AcmeMessageId { get; set; }
    public int? HttpStatus { get; set; }
    public long? DurationMs { get; set; }

    /// <summary>Redacted JSON: card token and email are masked before storage. Null for a query.</summary>
    public string? RequestBody { get; set; }

    public string? ResponseBody { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
