using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Domain.Models.Payments;
using Zapper.Payments.Domain.Payments;
using static Zapper.Payments.Domain.Enums.PaymentEventSource;
using static Zapper.Payments.UnitTests.Domain.PaymentEventFactory;

namespace Zapper.Payments.UnitTests.Domain;

[TestFixture]
public sealed class PaymentStateMachineTests
{
    private const long Requested = 1999;
    private const string NoFunds = "There was not enough money in the account.";

    private static PaymentProjection Derive(params PaymentEvent[] events) =>
        PaymentStateMachine.Derive(events, Requested);

    [Test, Property("Req", "REQ-17")]
    public void Derive_SyncApproval_IsApproved()
    {
        var result = Derive(Created(), Submitted(), Approved(SyncResponse, authorised: Requested));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(result.AuthorisedAmount, Is.EqualTo(Requested));
            Assert.That(result.ResponseCode, Is.EqualTo("00"));
            Assert.That(result.RequiresAttention, Is.False);
        }
    }

    [TestCase("51", false), TestCase("91", true)]
    [Property("Req", "REQ-18"), Property("Req", "DEC-14")]
    public void Derive_Decline_KeepsMessageAndClassifiesRetry(string code, bool retryable)
    {
        var result = Derive(Created(), Submitted(), Declined(SyncResponse, code, NoFunds));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Declined));
            Assert.That(result.Retryable, Is.EqualTo(retryable));
            Assert.That(result.ClientMessage, Is.EqualTo(NoFunds));
            Assert.That(result.AuthorisedAmount, Is.Null);
        }
    }

    [Test, Property("Req", "REQ-20"), Property("Req", "DEC-02")]
    public void Derive_SameEventTwice_ChangesNothing()
    {
        var approved = Approved(SyncResponse, authorised: Requested);
        var refund = Refunded(500);

        Assert.That(Derive(approved, refund, refund, approved), Is.EqualTo(Derive(approved, refund)));
    }

    [TestCase(false), TestCase(true)]
    [Property("Req", "REQ-21"), Property("Req", "REQ-23")]
    public void Derive_PartialRefundInEitherOrder_IsPartiallyRefunded(bool refundFirst)
    {
        var approved = Approved(SyncResponse, authorised: Requested);
        var refund = Refunded(500);

        var result = refundFirst ? Derive(refund, approved) : Derive(approved, refund);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.PartiallyRefunded));
            Assert.That(result.RefundedAmount, Is.EqualTo(500));
        }
    }

    [Test, Property("Req", "REQ-21")]
    public void Derive_RefundBeforeApproval_IsHeldThenApplied()
    {
        var early = Derive(Refunded(Requested));
        var later = Derive(Refunded(Requested), Approved(SyncResponse, authorised: Requested));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(early.Status, Is.EqualTo(PaymentStatus.Pending));
            Assert.That(early.RequiresAttention, Is.False);
            Assert.That(later.Status, Is.EqualTo(PaymentStatus.Refunded));
        }
    }

    [Test, Property("Req", "REQ-22")]
    public void Derive_FullReversal_IsReversed()
    {
        var result = Derive(Approved(SyncResponse, authorised: Requested), Reversed(Requested));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Reversed));
            Assert.That(result.ReversedAmount, Is.EqualTo(Requested));
            Assert.That(result.AttentionReasons, Is.Empty);
        }
    }

    [Test, Property("Req", "DEC-05")]
    public void Derive_RefundsAboveAuthorised_IsRefundedAndFlagged()
    {
        var result = Derive(
            Approved(SyncResponse, authorised: Requested), Refunded(1500, "a"), Refunded(1000, "b"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Refunded));
            Assert.That(result.AttentionReasons, Is.EqualTo("over-refunded"));
        }
    }

    [Test, Property("Req", "DEC-05")]
    public void Derive_RefundOnDecline_StaysDeclinedAndFlagged()
    {
        var result = Derive(Declined(SyncResponse, "51"), Refunded(500));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Declined));
            Assert.That(result.AttentionReasons, Is.EqualTo("adjustment-on-unapproved"));
        }
    }

    [Test, Property("Req", "ACME-18"), Property("Req", "DEC-16")]
    public void Derive_AdviceDisagreesWithSync_AdviceWinsAndFlagged()
    {
        var result = Derive(Approved(SyncResponse, authorised: Requested), Declined(PaymentAdvice, "51"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Declined));
            Assert.That(result.AuthorisedAmount, Is.Null);
            Assert.That(result.AttentionReasons, Is.EqualTo("conflicting-outcomes"));
        }
    }

    [Test, Property("Req", "REQ-24")]
    public void Derive_ReconcilerResolvesUnknown_IsApproved()
    {
        var unknown = Event(PaymentEventType.Unknown, PaymentEventSource.System, EventKeyHelper.Unknown("timeout", 1), 1);

        Assert.That(
            Derive(unknown, Approved(Reconciler, authorised: Requested)).Status,
            Is.EqualTo(PaymentStatus.Approved));
    }

    [Test, Property("Req", "DEC-05")]
    public void Derive_ApprovalAfterExpiry_IsApprovedAndFlagged()
    {
        var expired = Event(PaymentEventType.Expired, PaymentEventSource.System, EventKeyHelper.Expired(), 1);

        var result = Derive(expired, Approved(PaymentAdvice, amount: Requested));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(result.AttentionReasons, Is.EqualTo("approved-after-failed"));
        }
    }

    [Test, Property("Req", "ACME-17"), Property("Req", "DEC-15")]
    public void Derive_PartialAuthorisation_KeepsAuthorisedAmountOverAdviceAmount()
    {
        var sync = Approved(SyncResponse, authorised: 1000);
        var advice = Approved(PaymentAdvice, amount: Requested);

        var approved = Derive(sync, advice);
        var refunded = Derive(sync, advice, Refunded(1000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(approved.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(approved.AuthorisedAmount, Is.EqualTo(1000));
            Assert.That(approved.RequiresAttention, Is.False);
            Assert.That(refunded.Status, Is.EqualTo(PaymentStatus.Refunded));
        }
    }

    [Test, Property("Req", "DEC-15")]
    public void Derive_AdviceOnlyApproval_HoldsAdjustmentsUntilAmountConfirmed()
    {
        var advice = Approved(PaymentAdvice, amount: Requested);

        var unconfirmed = Derive(advice);
        var held = Derive(advice, Refunded(1000));
        var confirmed = Derive(advice, Refunded(1000), Approved(Reconciler, authorised: 1000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unconfirmed.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(unconfirmed.AuthorisedAmount, Is.Null);
            Assert.That(held.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(held.RequiresAttention, Is.False);
            Assert.That(confirmed.Status, Is.EqualTo(PaymentStatus.Refunded));
        }
    }

    [Test, Property("Req", "DEC-16")]
    public void Derive_AdviceWithoutMessage_KeepsSyncMessage()
    {
        var result = Derive(Declined(SyncResponse, "51", NoFunds), Declined(PaymentAdvice, "51"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ClientMessage, Is.EqualTo(NoFunds));
            Assert.That(result.AttentionReasons, Is.Empty);
        }
    }

    [Test, Property("Req", "DEC-16")]
    public void Derive_AcmeTime_ComesFromHighestRankedEventThatHasOne()
    {
        var sync = Approved(SyncResponse, authorised: Requested);
        sync.AcmeTransactionAt = sync.OccurredAt;
        var advice = Approved(PaymentAdvice, amount: Requested, second: 4);

        var result = Derive(sync, advice);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.AcmeTransactionAt, Is.EqualTo(sync.OccurredAt));
            Assert.That(result.OutcomeAt, Is.EqualTo(advice.OccurredAt));
        }
    }

    [Test, Property("Req", "DEC-05")]
    public void Derive_AuthorisedAboveRequested_IsCappedAndFlagged()
    {
        var result = Derive(Approved(SyncResponse, authorised: 2500));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.AuthorisedAmount, Is.EqualTo(Requested));
            Assert.That(result.AttentionReasons, Is.EqualTo("authorised-above-requested"));
        }
    }

    [Test, Property("Req", "DEC-05")]
    public void Derive_AdviceAmountDiffers_IsFlagged() =>
        Assert.That(
            Derive(Approved(PaymentAdvice, amount: 1000)).AttentionReasons,
            Is.EqualTo("advice-amount-mismatch"));

    [Test, Property("Req", "DEC-05")]
    public void Derive_PartialReversalWithRefund_IsReversedWithSortedReasons()
    {
        var result = Derive(Approved(SyncResponse, authorised: Requested), Reversed(1000), Refunded(500));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Reversed));
            Assert.That(result.AttentionReasons, Is.EqualTo("refund-and-reversal;reversal-amount-mismatch"));
        }
    }

    [Test, Property("Req", "DEC-05")]
    public void Derive_AnomalyEvent_AddsItsReason()
    {
        var anomaly = Event(PaymentEventType.Anomaly, PaymentEventSource.System, EventKeyHelper.Anomaly("unresolved-24h"), 9);
        anomaly.Reason = "unresolved-24h";

        var result = Derive(Created(), anomaly);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(PaymentStatus.Pending));
            Assert.That(result.RequiresAttention, Is.True);
            Assert.That(result.AttentionReasons, Is.EqualTo("unresolved-24h"));
        }
    }

    [Test, Property("Req", "DEC-02")]
    public void Derive_NoOutcome_FollowsFailedThenUnknownThenSubmitted()
    {
        var unknown = Event(PaymentEventType.Unknown, PaymentEventSource.System, EventKeyHelper.Unknown("timeout", 1), 2);
        var failed = Event(PaymentEventType.Failed, PaymentEventSource.System, EventKeyHelper.Failed("rejected"), 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Derive(Created()).Status, Is.EqualTo(PaymentStatus.Pending));
            Assert.That(Derive(Created(), Submitted()).Status, Is.EqualTo(PaymentStatus.Submitted));
            Assert.That(Derive(Submitted(), unknown).Status, Is.EqualTo(PaymentStatus.Unknown));
            Assert.That(Derive(Submitted(), unknown, failed).Status, Is.EqualTo(PaymentStatus.Failed));
        }
    }
}
