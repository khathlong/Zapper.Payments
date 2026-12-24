namespace Acme.Stub.Contracts.Payments;

public sealed record ResponseDetail(string Source, string Code, string Description, string ClientMessage);
