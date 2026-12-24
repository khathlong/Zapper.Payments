namespace Zapper.Payments.Domain.Outcomes;

/// <summary>Acme answered <c>409 E09</c>.</summary>
public sealed record ReferenceInUse(string ExistingTransactionId);
