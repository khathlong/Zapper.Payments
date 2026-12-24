namespace Zapper.Payments.Infrastructure.Models.Acme.Contracts;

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
