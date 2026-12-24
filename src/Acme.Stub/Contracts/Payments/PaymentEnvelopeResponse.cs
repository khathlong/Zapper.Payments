namespace Acme.Stub.Contracts.Payments;

public sealed record PaymentEnvelopeResponse(MessageHeader MessageHeader, PaymentResponse PaymentResponse, string StubVersion);
