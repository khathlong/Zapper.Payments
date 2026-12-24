using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Domain.Entities;

public sealed class Payment
{
    public Guid Id { get; set; }
    public string AppPaymentId { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public string CustomerId { get; set; } = string.Empty;
    public string SubMerchantId { get; set; } = string.Empty;
    public Guid StoredCardId { get; set; }
    public long Amount { get; set; }
    public string CurrencyCode { get; set; } = "ZAR";
    public string TransactionId { get; set; } = string.Empty;
    public string OrderNumber { get; set; } = string.Empty;
    public PaymentStatus Status { get; set; }
    public long? AuthorisedAmount { get; set; }
    public long RefundedAmount { get; set; }
    public long ReversedAmount { get; set; }
    public string? ResponseSource { get; set; }
    public string? ResponseCode { get; set; }
    public string? ClientMessage { get; set; }
    public string? AuthCode { get; set; }
    public string? ReconId { get; set; }
    public DateTimeOffset? AcmeTransactionAt { get; set; }
    public DateTimeOffset? OutcomeAt { get; set; }
    public bool Retryable { get; set; }
    public bool RequiresAttention { get; set; }
    public string AttentionReasons { get; set; } = string.Empty;
    public DateTimeOffset? NextReconcileAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? LastSentAt { get; set; }
    public int ReconcileAttempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}
