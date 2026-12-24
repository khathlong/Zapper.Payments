using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Models.Acme;

/// <summary>A notification in our own terms: how to find its payment, and what it says happened.</summary>
/// <param name="TransactionId">Set for a Payment Advice.</param>
/// <param name="OrderNumber">Set for a Transaction Status: the RRN.</param>
/// <param name="MerchantId">Set for a Payment Advice.</param>
/// <param name="CurrencyCode">As sent; null when absent.</param>
public sealed record MappedNotification(
    string? TransactionId,
    string? OrderNumber,
    string? MerchantId,
    string? CurrencyCode,
    PaymentEvent Event);
