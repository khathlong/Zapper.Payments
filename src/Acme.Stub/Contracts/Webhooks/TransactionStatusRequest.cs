using System.Text.Json.Serialization;

namespace Acme.Stub.Contracts.Webhooks;

/// <summary>Serialised in camelCase, in the field order of the appendix.</summary>
public sealed record TransactionStatusRequest(
    [property: JsonPropertyName("transactionUUID")] string TransactionUuid,
    string TransactionType,
    string TransactionDateTime,
    string Rrn,
    long TransactionAmount,
    string CurrencyCode,
    string TxResultCode,
    bool IsApproved,
    string StubVersion);
