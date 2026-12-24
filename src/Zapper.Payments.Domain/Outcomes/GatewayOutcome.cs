// C# 15 union types live only in this folder, so a fallback to .NET 8 stays contained.
namespace Zapper.Payments.Domain.Outcomes;

public union GatewayOutcome(
    Approved,
    Declined,
    Pending,
    NotFound,
    ReferenceInUse,
    NotSent,
    Unknown,
    Rejected,
    Misconfigured);
