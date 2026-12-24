namespace Zapper.Payments.Domain.Outcomes;

/// <summary>The bank approved.</summary>
public sealed record Approved(
    string ResponseCode,
    string? ResponseSource,
    string? ClientMessage,
    string? AuthCode,
    long? AuthorisedAmount,
    string? ReconId,
    DateTimeOffset? AcmeTransactionAt);
