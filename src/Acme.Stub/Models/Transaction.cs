using Acme.Stub.Contracts.Payments;

namespace Acme.Stub.Models;

public sealed record Transaction(
    PaymentRequest Request,
    PaymentResponse Outcome,
    DateTimeOffset StoredAt,
    DateTimeOffset ResolvesAt);
