using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zapper.Payments.Application.Interfaces.Seeding;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Migrator.Constants;
using Zapper.Payments.Migrator.Seed;

namespace Zapper.Payments.Migrator;

internal static partial class MigratorRun
{
    public static async Task ExecuteAsync(
        PaymentsDbContext db,
        IHistoricPaymentSeederService historicPayments,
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
            catch (Exception exception) when (attempt < MigratorConstants.ConnectionAttempts && exception is not OperationCanceledException)
            {
                LogWaiting(logger, attempt, MigratorConstants.ConnectionAttempts, exception.Message);
                await Task.Delay(MigratorConstants.RetryDelay, timeProvider, cancellationToken);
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

        // Each seeds in its own retried transaction, so this stays outside the execution strategy above.
        var historic = 0;
        foreach (var seed in SeedData.HistoricPayments)
        {
            historic += await historicPayments.SeedAsync(seed, cancellationToken) ? 1 : 0;
        }

        LogHistoricSeeded(logger, historic);
    }

    [LoggerMessage(LogLevel.Information, "{Count} pending migration(s): {Migrations}")]
    private static partial void LogPending(ILogger logger, int count, string migrations);

    [LoggerMessage(LogLevel.Warning, "Database not ready (attempt {Attempt}/{Attempts}): {Reason}")]
    private static partial void LogWaiting(ILogger logger, int attempt, int attempts, string reason);

    [LoggerMessage(LogLevel.Information, "Database schema is up to date")]
    private static partial void LogMigrated(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Seed data applied: {Added} row(s) added")]
    private static partial void LogSeeded(ILogger logger, int added);

    [LoggerMessage(LogLevel.Information, "Historic payments added: {Added}")]
    private static partial void LogHistoricSeeded(ILogger logger, int added);

    [LoggerMessage(LogLevel.Critical, "Migration failed")]
    public static partial void LogFailed(ILogger logger, Exception exception);
}
