using FsCheck;
using FsCheck.Fluent;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.UnitTests.Domain;

public static class PaymentScenarioArbitraries
{
    private const long Requested = 1999;

    public static Arbitrary<PaymentScenario> Scenario() => Arb.From(
        from submissions in Gen.Choose(0, 2)
        from authorisationCount in Gen.Choose(0, 3)
        from authorisations in Authorisation().ArrayOf(authorisationCount)
        from refundCount in Gen.Choose(0, 3)
        from refunds in Adjustment(PaymentEventType.Refunded).ArrayOf(refundCount)
        from reversalCount in Gen.Choose(0, 1)
        from reversals in Adjustment(PaymentEventType.Reversed).ArrayOf(reversalCount)
        from extraCount in Gen.Choose(0, 2)
        from extras in Extra().ArrayOf(extraCount)
        let events = new[] { PaymentEventFactory.Created() }
            .Concat(Enumerable.Range(1, submissions).Select(PaymentEventFactory.Submitted))
            .Concat(authorisations)
            .Concat(refunds)
            .Concat(reversals)
            .Concat(extras)
            // The database holds one event per key, so the generator does too.
            .DistinctBy(e => e.SourceEventKey)
            .ToArray()
        from shuffled in Gen.Shuffle(events)
        from repeats in Gen.Elements(events).ArrayOf(events.Length)
        from duplicated in Gen.Shuffle(events.Concat(repeats).ToArray())
        select new PaymentScenario(events, shuffled, duplicated, Requested));

    private static Gen<PaymentEvent> Authorisation() =>
        from source in Gen.Elements(
            PaymentEventSource.SyncResponse, PaymentEventSource.PaymentAdvice, PaymentEventSource.Reconciler)
        from approved in Gen.Elements(true, false)
        from code in Gen.Elements("51", "91")
        from amount in Gen.Elements<long?>(null, 1000, Requested, 2500)
        from message in Gen.Elements<string?>(null, "first", "second")
        from second in Gen.Choose(0, 5)
        select Build(source, approved, code, amount, message, second);

    private static PaymentEvent Build(
        PaymentEventSource source,
        bool approved,
        string code,
        long? amount,
        string? message,
        int second)
    {
        var advice = source == PaymentEventSource.PaymentAdvice;
        var result = approved
            ? PaymentEventFactory.Approved(source, advice ? null : amount, advice ? amount : null, second)
            : PaymentEventFactory.Declined(source, code, second: second);
        result.ClientMessage = message;
        return result;
    }

    private static Gen<PaymentEvent> Adjustment(PaymentEventType type) =>
        from id in Gen.Choose(1, 3)
        from amount in Gen.Elements(500L, 1000L, Requested)
        from second in Gen.Choose(0, 5)
        select type == PaymentEventType.Refunded
            ? PaymentEventFactory.Refunded(amount, $"refund-{id}", second)
            : PaymentEventFactory.Reversed(amount, $"reversal-{id}", second);

    private static Gen<PaymentEvent> Extra() =>
        from type in Gen.Elements(
            PaymentEventType.Unknown, PaymentEventType.Expired, PaymentEventType.Failed, PaymentEventType.Anomaly)
        from second in Gen.Choose(0, 5)
        select Extra(type, second);

    private static PaymentEvent Extra(PaymentEventType type, int second)
    {
        var extra = PaymentEventFactory.Event(type, PaymentEventSource.System, $"extra:{type}", second);
        extra.Reason = type == PaymentEventType.Anomaly ? "currency-mismatch" : null;
        return extra;
    }
}
