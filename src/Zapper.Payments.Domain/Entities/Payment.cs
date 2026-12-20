namespace Zapper.Payments.Domain.Entities;

public sealed class Payment
{
    public Guid Id { get; set; }
    public string AppPaymentId { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public string CustomerId { get; set; } = string.Empty;
    public string SubMerchantId { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string CurrencyCode { get; set; } = "ZAR";
    public string TransactionId { get; set; } = string.Empty;
    public string OrderNumber { get; set; } = string.Empty;
    public PaymentStatus Status { get; set; }
    public long? AuthorisedAmount { get; set; }
    public long RefundedAmount { get; set; }
    public string? ResponseSource { get; set; }
    public string? ResponseCode { get; set; }
    public string? ResponseDescription { get; set; }
    public string? ClientMessage { get; set; }
    public string? AuthCode { get; set; }
    public string? ReconId { get; set; }
    public DateTimeOffset? AcmeTransactionAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}
