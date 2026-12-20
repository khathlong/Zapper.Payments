using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Zapper.Payments.Infrastructure.Messaging;

/// <summary>Shell: queries Acme for payments in Unknown. Implemented with its spec.</summary>
public sealed partial class Reconciler(ILogger<Reconciler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogStarted(logger);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        finally
        {
            LogStopped(logger);
        }
    }

    [LoggerMessage(LogLevel.Information, "Reconciler started")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Reconciler stopped")]
    private static partial void LogStopped(ILogger logger);
}
