using Zapper.Payments.Infrastructure.Constants;

namespace Zapper.Payments.Infrastructure.Helpers.Payments;

/// <summary>Works out spec 04's backoffs from the values in DispatchConstants.</summary>
public static class DispatchScheduleHelper
{
    /// <summary>The backoff for a released row, or Acme's <paramref name="retryAfter"/> if that is longer.</summary>
    public static TimeSpan ReleaseDelay(int claimCount, TimeSpan retryAfter)
    {
        var backoff = Step(DispatchConstants.ReleaseSeconds, claimCount);
        return retryAfter > backoff ? retryAfter : backoff;
    }

    public static TimeSpan QueryDelay(int reconcileAttempts) => Step(DispatchConstants.QuerySeconds, reconcileAttempts);

    public static bool AttemptsExhausted(int attempts, int claimCount) =>
        attempts >= DispatchConstants.MaxAttempts || claimCount >= DispatchConstants.MaxClaims;

    // Counts start at 1; the last step repeats.
    private static TimeSpan Step(IReadOnlyList<int> seconds, int count) =>
        TimeSpan.FromSeconds(seconds[Math.Clamp(count, 1, seconds.Count) - 1]);
}
