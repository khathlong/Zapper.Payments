namespace Zapper.Payments.Infrastructure.Constants;

public static class AcmeConstants
{
    public const int TotalTimeoutSeconds = 60;

    public const int MaxRetries = 2;

    public const int MaxConcurrentRequests = 40;

    public const int RateQueueLimit = 50;

    public const int CardAcceptorNameLength = 40;

    public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(5);

    /// <summary>The wait reported when a request is held back locally.</summary>
    public static readonly TimeSpan LocalRetryAfter = TimeSpan.FromSeconds(1);
}
