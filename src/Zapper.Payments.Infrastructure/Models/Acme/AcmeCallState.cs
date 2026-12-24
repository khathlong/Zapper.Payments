using Polly;

namespace Zapper.Payments.Infrastructure.Models.Acme;

/// <summary>What one call's attempts did, carried in the Polly context.</summary>
internal sealed class AcmeCallState
{
    public static readonly ResiliencePropertyKey<AcmeCallState> Key = new("acme.call");

    /// <summary>No attempt starts once this is reached. Null for queries.</summary>
    public DateTimeOffset? Deadline { get; init; }

    public bool Attempted { get; set; }

    /// <summary>An attempt may have reached Acme, so "not sent" can no longer be claimed.</summary>
    public bool MightHaveReached { get; set; }
}
