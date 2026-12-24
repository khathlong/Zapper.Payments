namespace Zapper.Payments.Migrator.Constants;

internal static class MigratorConstants
{
    public const int ConnectionAttempts = 15;

    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
}
