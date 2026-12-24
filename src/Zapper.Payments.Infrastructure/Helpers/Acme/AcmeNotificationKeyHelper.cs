using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Infrastructure.Helpers.Acme;

/// <summary>Reads the dedupe key of a notification from the bytes as received (spec 03 §4.1).</summary>
public static class AcmeNotificationKeyHelper
{
    private const int MaxKeyLength = 150;

    /// <summary>The key, or null when the body is not a JSON object with the required field.</summary>
    public static string? Read(InboxSource source, ReadOnlyMemory<byte> body)
    {
        if (body.Span.StartsWith(Encoding.UTF8.Preamble))
        {
            body = body[Encoding.UTF8.Preamble.Length..];
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var required = source == InboxSource.PaymentAdvice ? "TransactionID" : "transactionUUID";
            if (!root.TryGetProperty(required, out var field)
                || field.ValueKind != JsonValueKind.String
                || field.GetString() is not { Length: > 0 } id)
            {
                return null;
            }

            return Limit(source == InboxSource.PaymentAdvice
                ? string.Join(
                    '|',
                    id,
                    Segment(root, "RequestType"),
                    Segment(root, "ResponseCode"),
                    Segment(root, "SystemsTraceAuditNumber"))
                : id);
        }
        // InvalidOperationException: a string that is not valid UTF-16, such as a lone surrogate.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Segment(JsonElement root, string name) => !root.TryGetProperty(name, out var field)
        ? null
        : field.ValueKind == JsonValueKind.String ? field.GetString() : field.GetRawText();

    // A NUL cannot be stored in Postgres, so it is hashed like a key that is too long.
    private static string Limit(string key) => key.Length <= MaxKeyLength && !key.Contains('\0', StringComparison.Ordinal)
        ? key
        : "h:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
