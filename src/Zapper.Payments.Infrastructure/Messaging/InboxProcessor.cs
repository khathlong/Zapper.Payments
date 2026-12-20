using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Zapper.Payments.Infrastructure.Messaging;

/// <summary>Shell: applies stored notifications to payments. Implemented with its spec.</summary>
public sealed partial class InboxProcessor(ILogger<InboxProcessor> logger) : BackgroundService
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

    [LoggerMessage(LogLevel.Information, "InboxProcessor started")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(LogLevel.Information, "InboxProcessor stopped")]
    private static partial void LogStopped(ILogger logger);
}
