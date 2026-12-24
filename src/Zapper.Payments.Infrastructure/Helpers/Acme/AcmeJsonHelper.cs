using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zapper.Payments.Infrastructure.Helpers.Acme;

/// <summary>Unknown fields are ignored (the System.Text.Json default); Acme adds them without notice.</summary>
public static class AcmeJsonHelper
{
    /// <summary>Payment API and Payment Advice: PascalCase.</summary>
    public static JsonSerializerOptions PascalCase { get; } = new()
    {
        PropertyNamingPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Transaction Status webhook: camelCase.</summary>
    public static JsonSerializerOptions CamelCase { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
