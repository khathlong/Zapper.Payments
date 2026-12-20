using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Zapper.Payments.Application.Persistence;
using Zapper.Payments.Migrator.Seed;

namespace Zapper.Payments.Migrator;

internal static partial class MigratorRun
{
    private const int ConnectionAttempts = 15;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    public static async Task ExecuteAsync(
        PaymentsDbContext db,
        TimeProvider timeProvider,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        // MigrateAsync creates a missing database, so only an unreachable server is retried here.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
                LogPending(logger, pending.Count, string.Join(", ", pending));
                break;
            }
            catch (Exception exception) when (attempt < ConnectionAttempts && exception is not OperationCanceledException)
            {
                LogWaiting(logger, attempt, ConnectionAttempts, exception.Message);
                await Task.Delay(RetryDelay, timeProvider, cancellationToken);
            }
        }

        await db.Database.MigrateAsync(cancellationToken);
        LogMigrated(logger);

        // The retrying execution strategy re-runs the whole unit, so start from a clean tracker.
        var added = await db.Database.CreateExecutionStrategy().ExecuteAsync(
            async token =>
            {
                db.ChangeTracker.Clear();
                return await SeedData.ApplyAsync(db, timeProvider, token);
            },
            cancellationToken);
        LogSeeded(logger, added);
    }

    [LoggerMessage(LogLevel.Information, "{Count} pending migration(s): {Migrations}")]
    private static partial void LogPending(ILogger logger, int count, string migrations);

    [LoggerMessage(LogLevel.Warning, "Database not ready (attempt {Attempt}/{Attempts}): {Reason}")]
    private static partial void LogWaiting(ILogger logger, int attempt, int attempts, string reason);

    [LoggerMessage(LogLevel.Information, "Database schema is up to date")]
    private static partial void LogMigrated(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Seed data applied: {Added} row(s) added")]
    private static partial void LogSeeded(ILogger logger, int added);

    [LoggerMessage(LogLevel.Critical, "Migration failed")]
    public static partial void LogFailed(ILogger logger, Exception exception);
}
