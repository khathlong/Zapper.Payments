using Microsoft.Extensions.Options;
using Zapper.Payments.Application.Interfaces.Notifications;
using Zapper.Payments.Worker.Constants;

namespace Zapper.Payments.Worker.Workers;

/// <summary>
/// Applies stored notifications. On shutdown it starts no new batch, and lets the one in hand finish until the
/// shutdown timeout is nearly spent.
/// </summary>
public sealed partial class InboxProcessingWorker(
    IInboxProcessorService processor,
    IOptions<HostOptions> hostOptions,
    TimeProvider timeProvider,
    ILogger<InboxProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var abort = new CancellationTokenSource();
        await using var registration = stoppingToken.Register(
            () => abort.CancelAfter(hostOptions.Value.ShutdownTimeout - WorkerConstants.ShutdownMargin));

        LogStarted(logger);
        while (!stoppingToken.IsCancellationRequested)
        {
            var batchWasFull = false;
            try
            {
                var result = await processor.ProcessBatchAsync(WorkerConstants.InboxBatchSize, abort.Token);
                batchWasFull = result.Claimed == WorkerConstants.InboxBatchSize;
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
                await Task.Delay(WorkerConstants.InboxInterval, timeProvider, stoppingToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        LogStopped(logger);
    }

    [LoggerMessage(LogLevel.Information, "InboxProcessingWorker started")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(LogLevel.Information, "InboxProcessingWorker stopped")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Inbox processing failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
