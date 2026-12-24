namespace Zapper.Payments.Infrastructure.Models.Acme.Contracts;

public sealed record PaymentRequest(
    string MerchantID,
    string TransactionID,
    string OrderNumber,
    long Amount,
    string CurrencyCode,
    string PaymentService,
    CardRequest Card,
    string CardOnFileScenario,
    string SubMerchantID,
    string MerchantCategoryCode,
    string CardAcceptorName,
    string? Email);
