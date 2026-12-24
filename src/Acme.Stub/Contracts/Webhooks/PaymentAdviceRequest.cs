namespace Acme.Stub.Contracts.Webhooks;

public sealed record PaymentAdviceRequest(
    string RequestType,
    string MerchantID,
    string TransactionID,
    string TransactionDateTime,
    string OrderNumber,
    string ReconID,
    string RetrievalReferenceNumber,
    string SystemsTraceAuditNumber,
    long Amount,
    string CurrencyCode,
    string PaymentService,
    string TransactionStatus,
    string ResponseSource,
    string ResponseCode,
    string ResponseDescription,
    string AuthCode,
    string MaskedCardNumber,
    string CommProtocol,
    string StubVersion);
