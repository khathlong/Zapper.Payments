using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Models.Payments;
using Zapper.Payments.Domain.Payments;
using FsProperty = FsCheck.NUnit.PropertyAttribute;
using ReqProperty = NUnit.Framework.PropertyAttribute;

namespace Zapper.Payments.UnitTests.Domain;

// FsCheck supplies the arguments, which the NUnit analyser cannot see.
#pragma warning disable NUnit1027

[TestFixture]
public sealed class PaymentStateMachinePropertyTests
{
    private const int Runs = 1000;

    private static PaymentProjection Derive(IReadOnlyList<PaymentEvent> events, PaymentScenario scenario) =>
        PaymentStateMachine.Derive(events, scenario.RequestedAmount);

    [FsProperty(Arbitrary = [typeof(PaymentScenarioArbitraries)], MaxTest = Runs), ReqProperty("Req", "DEC-02")]
    public bool Derive_AnyOrder_GivesTheSameProjection(PaymentScenario scenario) =>
        Derive(scenario.Events, scenario) == Derive(scenario.Shuffled, scenario);

    [FsProperty(Arbitrary = [typeof(PaymentScenarioArbitraries)], MaxTest = Runs), ReqProperty("Req", "REQ-20")]
    public bool Derive_DuplicatedEvents_GiveTheSameProjection(PaymentScenario scenario) =>
        Derive(scenario.Events, scenario) == Derive(scenario.Duplicated, scenario);

    [FsProperty(Arbitrary = [typeof(PaymentScenarioArbitraries)], MaxTest = Runs), ReqProperty("Req", "DEC-15")]
    public bool Derive_AnyEvents_NeverInventsMoney(PaymentScenario scenario)
    {
        var result = Derive(scenario.Events, scenario);
        var confirmed = scenario.Events.Any(e => e.EventType == PaymentEventType.Approved
            && e.Source is PaymentEventSource.SyncResponse or PaymentEventSource.Reconciler
            && e.AuthorisedAmount is not null);

        return result.RefundedAmount >= 0
            && result.ReversedAmount >= 0
            && (result.AuthorisedAmount is null || (confirmed && result.AuthorisedAmount <= scenario.RequestedAmount));
    }

    [FsProperty(Arbitrary = [typeof(PaymentScenarioArbitraries)], MaxTest = Runs), ReqProperty("Req", "REQ-17")]
    public bool Derive_ApprovedStatus_HasAnApprovedEvent(PaymentScenario scenario) =>
        Derive(scenario.Events, scenario).Status is not (PaymentStatus.Approved or PaymentStatus.PartiallyRefunded
            or PaymentStatus.Refunded or PaymentStatus.Reversed)
        || scenario.Events.Any(e => e.EventType == PaymentEventType.Approved);

    [FsProperty(Arbitrary = [typeof(PaymentScenarioArbitraries)], MaxTest = Runs), ReqProperty("Req", "DEC-05")]
    public bool Derive_Attention_IsAlwaysExplained(PaymentScenario scenario)
    {
        var result = Derive(scenario.Events, scenario);
        return result.RequiresAttention == (result.AttentionReasons.Length > 0);
    }
}
