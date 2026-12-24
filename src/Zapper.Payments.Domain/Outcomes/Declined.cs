namespace Zapper.Payments.Domain.Outcomes;

/// <summary>The bank or gateway declined.</summary>
public sealed record Declined(
    string ResponseCode,
    string? ResponseSource,
    string? Description,
    string? ClientMessage,
    DateTimeOffset? AcmeTransactionAt);
