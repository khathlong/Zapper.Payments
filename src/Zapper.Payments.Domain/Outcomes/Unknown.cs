namespace Zapper.Payments.Domain.Outcomes;

/// <summary>The request may have reached Acme; the outcome is not known.</summary>
public sealed record Unknown(string Reason);
