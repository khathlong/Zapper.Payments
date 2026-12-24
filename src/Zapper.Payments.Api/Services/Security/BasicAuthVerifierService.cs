using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Zapper.Payments.Api.Interfaces.Security;
using Zapper.Payments.Api.Options;

namespace Zapper.Payments.Api.Services.Security;

/// <summary>Checks the Payment Advice "Authorization: Basic" header against current and previous passwords.</summary>
public sealed class BasicAuthVerifierService(IOptions<WebhookOptions> options) : IBasicAuthVerifierService
{
    public bool IsValid(string? authorizationHeader)
    {
        const string scheme = "Basic ";
        if (authorizationHeader?.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) != true)
        {
            return false;
        }

        var buffer = new byte[authorizationHeader.Length];
        if (!Convert.TryFromBase64String(authorizationHeader[scheme.Length..].Trim(), buffer, out var written))
        {
            return false;
        }

        var presented = buffer.AsSpan(0, written);
        var webhook = options.Value;

        // Non-short-circuit "|" so both candidates are always compared.
        return Matches(presented, webhook.AdviceUsername, webhook.AdvicePassword)
            | Matches(presented, webhook.AdviceUsername, webhook.AdvicePasswordPrevious);
    }

    private static bool Matches(ReadOnlySpan<byte> presented, string username, string? password) =>
        !string.IsNullOrEmpty(password)
        && CryptographicOperations.FixedTimeEquals(presented, Encoding.UTF8.GetBytes($"{username}:{password}"));
}
