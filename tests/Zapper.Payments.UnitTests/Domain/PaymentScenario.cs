using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.UnitTests.Domain;

/// <summary>One generated payment: its events, and the same events reordered and repeated.</summary>
public sealed record PaymentScenario(
    IReadOnlyList<PaymentEvent> Events,
    IReadOnlyList<PaymentEvent> Shuffled,
    IReadOnlyList<PaymentEvent> Duplicated,
    long RequestedAmount)
{
    public override string ToString() =>
        $"requested {RequestedAmount}: " + string.Join(
            ", ",
            Events.Select(e => $"{e.EventType}/{e.Source}/{e.Amount}/{e.AuthorisedAmount}@{e.OccurredAt:ss}"));
}
