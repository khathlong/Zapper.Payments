namespace Zapper.Payments.Domain.Outcomes;

/// <summary>Acme refused the request as invalid.</summary>
public sealed record Rejected(string Code, string? Description);
