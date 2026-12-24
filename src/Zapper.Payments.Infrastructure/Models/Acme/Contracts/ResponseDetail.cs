namespace Zapper.Payments.Infrastructure.Models.Acme.Contracts;

public sealed record ResponseDetail(string? Source, string? Code, string? Description, string? ClientMessage);
