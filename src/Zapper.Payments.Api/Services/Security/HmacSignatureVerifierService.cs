using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Zapper.Payments.Api.Interfaces.Security;
using Zapper.Payments.Api.Options;

namespace Zapper.Payments.Api.Services.Security;

/// <summary>Checks the x-signature header: Base64 HMAC-SHA256 over the exact request body bytes.</summary>
public sealed class HmacSignatureVerifierService(IOptions<WebhookOptions> options) : IHmacSignatureVerifierService
{
    public bool IsValid(ReadOnlySpan<byte> body, string? signature)
    {
        Span<byte> presented = stackalloc byte[HMACSHA256.HashSizeInBytes];
        if (signature is null
            || !Convert.TryFromBase64String(signature, presented, out var written)
            || written != HMACSHA256.HashSizeInBytes)
        {
            return false;
        }

        var webhook = options.Value;

        // Non-short-circuit "|" so both candidates are always compared.
        return Matches(body, presented, webhook.WebhookSecret)
            | Matches(body, presented, webhook.WebhookSecretPrevious);
    }

    private static bool Matches(ReadOnlySpan<byte> body, ReadOnlySpan<byte> presented, string? secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return false;
        }

        Span<byte> expected = stackalloc byte[HMACSHA256.HashSizeInBytes];
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body, expected);
        return CryptographicOperations.FixedTimeEquals(presented, expected);
    }
}
