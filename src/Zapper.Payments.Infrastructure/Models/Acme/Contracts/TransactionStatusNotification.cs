using System.Text.Json.Serialization;

namespace Zapper.Payments.Infrastructure.Models.Acme.Contracts;

public sealed record TransactionStatusNotification(
    [property: JsonPropertyName("transactionUUID")] string? TransactionUuid,
    string? TransactionType,
    string? TransactionDateTime,
    string? Rrn,
    long? TransactionAmount,
    string? CurrencyCode,
    string? TxResultCode,
    bool? IsApproved);
