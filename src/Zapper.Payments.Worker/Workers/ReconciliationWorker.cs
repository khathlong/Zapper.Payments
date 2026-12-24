using Microsoft.Extensions.Options;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Worker.Constants;
using Zapper.Payments.Worker.Options;

namespace Zapper.Payments.Worker.Workers;

/// <summary>
/// Queries Acme for unsettled payments. On shutdown it starts no new batch, and lets queries in flight finish until
/// the shutdown timeout is nearly spent.
/// </summary>
public sealed partial class ReconciliationWorker(
    IPaymentReconcilerService reconciler,
    IOptions<WorkerOptions> options,
    IOptions<HostOptions> hostOptions,
    TimeProvider timeProvider,
    ILogger<ReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var abort = new CancellationTokenSource();
        await using var registration = stoppingToken.Register(
            () => abort.CancelAfter(hostOptions.Value.ShutdownTimeout - WorkerConstants.ShutdownMargin));
        var interval = TimeSpan.FromSeconds(options.Value.ReconcilerIntervalSeconds);

        LogStarted(logger);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await reconciler.ReconcileBatchAsync(WorkerConstants.ReconcileBatchSize, abort.Token);
            }
            catch (OperationCanceledException) when (abort.IsCancellationRequested)
            {
                // The shutdown timeout is nearly spent.
            }
            catch (Exception exception)
            {
                LogFailed(logger, exception);
            }

            await Task.Delay(interval, timeProvider, stoppingToken)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        LogStopped(logger);
    }

    [LoggerMessage(LogLevel.Information, "ReconciliationWorker started")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(LogLevel.Information, "ReconciliationWorker stopped")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Reconciliation failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
