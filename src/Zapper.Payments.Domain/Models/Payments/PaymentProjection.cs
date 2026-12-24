using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Domain.Models.Payments;

/// <summary>What a payment's events say about it. Every member compares structurally.</summary>
public sealed record PaymentProjection(
    PaymentStatus Status,
    long? AuthorisedAmount,
    long RefundedAmount,
    long ReversedAmount,
    string? ResponseCode,
    string? ResponseSource,
    string? ClientMessage,
    string? AuthCode,
    string? ReconId,
    DateTimeOffset? AcmeTransactionAt,
    DateTimeOffset? OutcomeAt,
    bool Retryable,
    bool RequiresAttention,
    string AttentionReasons);
