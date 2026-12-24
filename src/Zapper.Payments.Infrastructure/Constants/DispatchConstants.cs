namespace Zapper.Payments.Infrastructure.Constants;

/// <summary>Spec 04's limits and backoffs.</summary>
public static class DispatchConstants
{
    public const int MaxAttempts = 5;

    public const int MaxClaims = 10;

    /// <summary>An outbox lease must outlast the longest Acme call by this much.</summary>
    public const int MinimumOutboxLeaseSeconds = AcmeConstants.TotalTimeoutSeconds + 15;

    /// <summary>How long the reconciliation claim hides a payment from other sweeps.</summary>
    public static readonly TimeSpan QueryClaim = TimeSpan.FromSeconds(60);

    /// <summary>A payment left in Submitted this long is queried.</summary>
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(5);

    /// <summary>A "not found" is believed only this long after the last send.</summary>
    public static readonly TimeSpan NotFoundGrace = TimeSpan.FromMinutes(2);

    public static readonly TimeSpan UnresolvedAfter = TimeSpan.FromHours(24);

    public static IReadOnlyList<int> ReleaseSeconds { get; } = [1, 2, 5, 10, 30];

    public static IReadOnlyList<int> QuerySeconds { get; } = [10, 30, 60, 300, 900, 3600];
}
