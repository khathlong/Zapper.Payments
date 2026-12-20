namespace Zapper.Payments.Infrastructure.Acme.Contracts;

public sealed record AcmePaymentRequest(MessageHeader MessageHeader, PaymentRequest PaymentRequest);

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

public sealed record CardRequest(string Token);
