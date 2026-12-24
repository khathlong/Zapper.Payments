using System.Security.Cryptography;
using System.Text.Json;
using Zapper.Payments.Infrastructure.Constants;

namespace Zapper.Payments.Infrastructure.Helpers.Payments;

/// <summary>Tells a resubmission of a request apart from a different request under the same ID.</summary>
public static class RequestHashHelper
{
    /// <summary>Lowercase SHA-256 of a JSON array, which no separator character inside a value can confuse.</summary>
    public static string Compute(string customerId, string subMerchantId, long amount) =>
        Convert.ToHexStringLower(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes<object[]>([customerId, subMerchantId, amount, PaymentConstants.CurrencyCode])));
}
