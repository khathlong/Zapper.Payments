using System.Globalization;

namespace Zapper.Payments.Infrastructure.Helpers.Acme;

/// <summary>Acme's times are SAST without an offset: a fixed +02:00.</summary>
public static class SastClockHelper
{
    private const string Pattern = "yyyy-MM-ddTHH:mm:ss.fff";

    private static readonly TimeSpan Offset = TimeSpan.FromHours(2);

    public static string Format(DateTimeOffset instant) =>
        instant.ToOffset(Offset).ToString(Pattern, CultureInfo.InvariantCulture);

    /// <summary>The instant in UTC, or null when the value cannot be read.</summary>
    public static DateTimeOffset? Parse(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Offset).ToUniversalTime()
            : null;
}
