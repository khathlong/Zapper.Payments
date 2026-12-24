using Microsoft.Extensions.Diagnostics.HealthChecks;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Worker.Constants;

namespace Zapper.Payments.Worker.Workers;

/// <summary>Touches the heartbeat file only while the readiness checks pass.</summary>
public sealed partial class HeartbeatService(
    HealthCheckService healthChecks,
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
        var report = await healthChecks.CheckHealthAsync(
            check => check.Tags.Contains(HealthConstants.ReadyTag),
            cancellationToken);

        if (report.Status != HealthStatus.Healthy)
        {
            LogUnhealthy(logger, report.Status);
            return;
        }

        await File.WriteAllTextAsync(
            HeartbeatConstants.Path,
            timeProvider.GetUtcNow().ToString("O"),
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "Heartbeat skipped: readiness is {Status}")]
    private static partial void LogUnhealthy(ILogger logger, HealthStatus status);

    [LoggerMessage(LogLevel.Error, "Heartbeat failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
