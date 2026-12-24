using Microsoft.Extensions.Options;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Worker.Constants;
using Zapper.Payments.Worker.Options;

namespace Zapper.Payments.Worker.Workers;

/// <summary>
/// Sends outbox messages to Acme. On shutdown it stops claiming at once, and lets calls in flight finish until the
/// shutdown timeout is nearly spent.
/// </summary>
public sealed partial class OutboxDispatchWorker(
    IOutboxDispatcherService dispatcher,
    IOptions<WorkerOptions> options,
    IOptions<HostOptions> hostOptions,
    TimeProvider timeProvider,
    ILogger<OutboxDispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var abort = new CancellationTokenSource();
        var stopRequestedAt = DateTimeOffset.MaxValue;
        var finishedDuringShutdown = 0;
        await using var registration = stoppingToken.Register(() =>
        {
            stopRequestedAt = timeProvider.GetUtcNow();
            abort.CancelAfter(hostOptions.Value.ShutdownTimeout - WorkerConstants.ShutdownMargin);
        });
        var lease = TimeSpan.FromSeconds(options.Value.OutboxLeaseSeconds);

        LogStarted(logger);
        while (!stoppingToken.IsCancellationRequested)
        {
            var batchWasFull = false;
            try
            {
                var result = await dispatcher.DispatchBatchAsync(WorkerConstants.DispatchBatchSize, lease, abort.Token);
                finishedDuringShutdown += result.FinishedAt.Count(at => at >= stopRequestedAt);
                batchWasFull = result.Claimed == WorkerConstants.DispatchBatchSize;
            }
            catch (OperationCanceledException) when (abort.IsCancellationRequested)
            {
                // The shutdown timeout is nearly spent.
            }
            catch (Exception exception)
            {
                LogFailed(logger, exception);
            }

            if (!batchWasFull)
            {
                await Task.Delay(WorkerConstants.DispatchInterval, timeProvider, stoppingToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        LogStopped(logger, finishedDuringShutdown);
    }

    [LoggerMessage(LogLevel.Information, "OutboxDispatchWorker started")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(LogLevel.Information, "OutboxDispatchWorker stopped; {Finished} rows finished during shutdown")]
    private static partial void LogStopped(ILogger logger, int finished);

    [LoggerMessage(LogLevel.Error, "Outbox dispatch failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
