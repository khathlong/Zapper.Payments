using System.Text.Json.Serialization;

namespace Acme.Stub.Contracts;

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
    string CommProtocol);

/// <summary>Serialised in camelCase, in the field order of the appendix.</summary>
public sealed record TransactionStatusRequest(
    [property: JsonPropertyName("transactionUUID")] string TransactionUuid,
    string TransactionType,
    string TransactionDateTime,
    string Rrn,
    long TransactionAmount,
    string CurrencyCode,
    string TxResultCode,
    bool IsApproved);

/// <summary>Demo control, not part of Acme.</summary>
public sealed record TriggerStatusRequest(string? Rrn, long? Amount, string? Type, string? TransactionUuid);

public sealed record TriggerStatusResponse(string TransactionUuid, bool Delivered);
