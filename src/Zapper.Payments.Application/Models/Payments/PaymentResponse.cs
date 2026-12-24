using Zapper.Payments.Application.Enums.Payments;

namespace Zapper.Payments.Application.Models.Payments;

/// <summary>A payment as the app sees it.</summary>
/// <param name="Reference">The order number: the reference printed on statements.</param>
/// <param name="AuthorisedAmount">Null until the bank's authorised amount is confirmed.</param>
public sealed record PaymentResponse(
    string AppPaymentId,
    string Reference,
    PaymentStatusView Status,
    long Amount,
    long? AuthorisedAmount,
    long RefundedAmount,
    string CurrencyCode,
    string? Message,
    bool Retryable,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
