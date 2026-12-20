namespace Acme.Stub.Contracts;

// The stub's own copy of the contract, written from the brief's appendix. Never shared with the service.

public sealed record MessageHeader(string? MessageDateTime, string? MessageID, string? Channel);

public sealed record PaymentEnvelopeRequest(MessageHeader? MessageHeader, PaymentRequest? PaymentRequest);

public sealed record PaymentRequest(
    string? MerchantID,
    string? TransactionID,
    string? OrderNumber,
    long? Amount,
    string? CurrencyCode,
    string? PaymentService,
    CardRequest? Card,
    string? CardOnFileScenario,
    string? SubMerchantID,
    string? MerchantCategoryCode,
    string? CardAcceptorName,
    string? Email);

public sealed record CardRequest(string? Token);

public sealed record PaymentEnvelopeResponse(MessageHeader MessageHeader, PaymentResponse PaymentResponse);

public sealed record PaymentResponse(
    string? TransactionID,
    string? TransactionDateTime,
    string? OrderNumber,
    string? ReconID,
    string? RetrievalReferenceNumber,
    string? AuthCode,
    string TransactionStatus,
    ResponseDetail ResponseDetail,
    long? AuthAmount);

public sealed record ResponseDetail(string Source, string Code, string Description, string ClientMessage);
