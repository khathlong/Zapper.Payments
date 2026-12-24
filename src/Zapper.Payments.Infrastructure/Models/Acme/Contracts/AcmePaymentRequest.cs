namespace Zapper.Payments.Infrastructure.Models.Acme.Contracts;

public sealed record AcmePaymentRequest(MessageHeader MessageHeader, PaymentRequest PaymentRequest);
