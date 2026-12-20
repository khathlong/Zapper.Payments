namespace Zapper.Payments.Infrastructure.Acme.Contracts;

/// <summary>Also the body of the transaction query and of errors. Inbound, so everything is nullable.</summary>
public sealed record AcmePaymentResponse(MessageHeader? MessageHeader, PaymentResponse? PaymentResponse);

public sealed record PaymentResponse(
    string? TransactionID,
    string? TransactionDateTime,
    string? OrderNumber,
    string? ReconID,
    string? RetrievalReferenceNumber,
    string? AuthCode,
    string? TransactionStatus,
    ResponseDetail? ResponseDetail,
    long? AuthAmount);

public sealed record ResponseDetail(string? Source, string? Code, string? Description, string? ClientMessage);
