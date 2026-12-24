namespace Zapper.Payments.Domain.Outcomes;

/// <summary>Nothing reached Acme.</summary>
public sealed record NotSent(TimeSpan? RetryAfter);
