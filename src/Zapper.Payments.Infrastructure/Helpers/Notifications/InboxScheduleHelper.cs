using Zapper.Payments.Infrastructure.Constants;

namespace Zapper.Payments.Infrastructure.Helpers.Notifications;

/// <summary>Works out spec 03's retry delay from the values in InboxConstants.</summary>
public static class InboxScheduleHelper
{
    /// <summary>Attempts start at 1; the last step repeats.</summary>
    public static TimeSpan RetryDelay(int attempts) =>
        TimeSpan.FromSeconds(InboxConstants.RetrySeconds[Math.Clamp(attempts, 1, InboxConstants.RetrySeconds.Count) - 1]);
}
