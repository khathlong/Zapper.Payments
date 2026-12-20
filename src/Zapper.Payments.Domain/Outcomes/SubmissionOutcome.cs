// C# 15 union types live only in this folder, so a fallback to .NET 8 stays contained.
namespace Zapper.Payments.Domain.Outcomes;

public sealed record Approved(long AuthorisedAmount, string? AuthCode);

public sealed record Declined(string ResponseCode, string? ClientMessage);

/// <summary>Acme may or may not have processed the payment; resolve it with the transaction query.</summary>
public sealed record Unresolved(string Reason);

public union SubmissionOutcome(Approved, Declined, Unresolved);
