using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zapper.Payments.Application.Persistence;

namespace Zapper.Payments.Infrastructure.Observability;

/// <summary>Touches the heartbeat file only while the database is reachable.</summary>
public sealed partial class HeartbeatService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<HeartbeatService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        do
        {
            try
            {
                await BeatAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task BeatAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

        if (!await db.Database.CanConnectAsync(cancellationToken))
        {
            LogDatabaseUnreachable(logger);
            return;
        }

        await File.WriteAllTextAsync(
            ContainerHealthProbe.HeartbeatPath,
            timeProvider.GetUtcNow().ToString("O"),
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "Heartbeat skipped: database unreachable")]
    private static partial void LogDatabaseUnreachable(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Heartbeat failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
