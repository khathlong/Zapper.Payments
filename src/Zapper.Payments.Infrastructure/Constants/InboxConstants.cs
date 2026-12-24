namespace Zapper.Payments.Infrastructure.Constants;

/// <summary>Spec 03's limits and backoffs.</summary>
public static class InboxConstants
{
    public const int MaxFailures = 10;

    /// <summary>How long a claimed row stays locked.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    /// <summary>A notification whose payment has not appeared this long after receipt is parked.</summary>
    public static readonly TimeSpan NotFoundLimit = TimeSpan.FromHours(24);

    public static IReadOnlyList<int> RetrySeconds { get; } = [5, 15, 60, 300, 900, 3600];
}
