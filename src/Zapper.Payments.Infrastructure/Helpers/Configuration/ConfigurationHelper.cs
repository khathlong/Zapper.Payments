using Microsoft.Extensions.Configuration;

namespace Zapper.Payments.Infrastructure.Helpers.Configuration;

internal static class ConfigurationHelper
{
    /// <summary>Reads a value needed while the host is still being built, failing with a clear message.</summary>
    public static string GetRequired(this IConfiguration configuration, string name)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var value = configuration[name];
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Required environment variable '{name}' is not set.")
            : value;
    }
}
