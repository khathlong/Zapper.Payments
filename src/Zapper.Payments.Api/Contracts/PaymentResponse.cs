namespace Zapper.Payments.Api.Contracts;

public sealed record PaymentResponse(
    string AppPaymentId,
    string Status,
    long Amount,
    string CurrencyCode,
    long? AuthorisedAmount,
    long RefundedAmount,
    string? ResponseCode,
    string? ClientMessage,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
