using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Zapper.Payments.Infrastructure.Messaging;

/// <summary>Shell: submits outbox messages to Acme. Implemented with its spec.</summary>
public sealed partial class OutboxRelay(ILogger<OutboxRelay> logger) : BackgroundService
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

    [LoggerMessage(LogLevel.Information, "OutboxRelay started")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(LogLevel.Information, "OutboxRelay stopped")]
    private static partial void LogStopped(ILogger logger);
}
