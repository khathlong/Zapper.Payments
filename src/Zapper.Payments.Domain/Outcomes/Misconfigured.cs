namespace Zapper.Payments.Domain.Outcomes;

/// <summary>Our credentials are wrong.</summary>
public sealed record Misconfigured(string Code);
