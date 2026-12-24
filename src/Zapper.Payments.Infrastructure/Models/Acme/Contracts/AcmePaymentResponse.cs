namespace Zapper.Payments.Infrastructure.Models.Acme.Contracts;

/// <summary>Also the body of the transaction query and of errors. Inbound, so everything is nullable.</summary>
public sealed record AcmePaymentResponse(MessageHeader? MessageHeader, PaymentResponse? PaymentResponse);
