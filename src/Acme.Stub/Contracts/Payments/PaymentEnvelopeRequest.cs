namespace Acme.Stub.Contracts.Payments;

// The stub's contracts are its own copy, written from the brief's appendix. Never shared with the service.
public sealed record PaymentEnvelopeRequest(MessageHeader? MessageHeader, PaymentRequest? PaymentRequest);
