using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Models.Payments;

namespace Zapper.Payments.UnitTests.Infrastructure;

/// <summary>Spec 04 §4.3 step 7 and §5.3: which events each outcome appends.</summary>
[TestFixture]
public sealed class OutcomeEventHelperTests
{
    private const string TransactionId = "tx-1";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    [Test, Property("Req", "REQ-17")]
    public void ForSubmission_Approved_CarriesWhatTheBankSaid()
    {
        var handling = Submission(new Approved("00", "Acquirer", "Approved.", "123456", 1000, "MR1", Now));

        var appended = handling.Events.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(handling.ReleaseAfter, Is.Null);
            Assert.That(appended.EventType, Is.EqualTo(PaymentEventType.Approved));
            Assert.That(appended.Source, Is.EqualTo(PaymentEventSource.SyncResponse));
            Assert.That(appended.SourceEventKey, Is.EqualTo("sync:2"));
            Assert.That(appended.AuthorisedAmount, Is.EqualTo(1000));
            Assert.That(appended.AuthCode, Is.EqualTo("123456"));
            Assert.That(appended.ReconId, Is.EqualTo("MR1"));
            Assert.That(appended.ClientMessage, Is.EqualTo("Approved."));
            Assert.That(appended.OccurredAt, Is.EqualTo(Now));
        }
    }

    [Test, Property("Req", "REQ-18")]
    public void ForSubmission_Declined_CarriesCodeAndMessage()
    {
        var handling = Submission(new Declined("51", "Acquirer", "Insufficient funds", "Not enough money.", Now));

        var appended = handling.Events.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(appended.EventType, Is.EqualTo(PaymentEventType.Declined));
            Assert.That(appended.ResponseCode, Is.EqualTo("51"));
            Assert.That(appended.ClientMessage, Is.EqualTo("Not enough money."));
        }
    }

    [Test, Property("Req", "REQ-24")]
    public void ForSubmission_Unknown_IsKeyedByReasonAndAttempt() =>
        AssertKeys(Submission(new Unknown("timeout")), "unknown:timeout:2");

    [Test, Property("Req", "ACME-08")]
    public void ForSubmission_OurOwnReferenceInUse_IsUnknownNeverFailed() =>
        AssertKeys(Submission(new ReferenceInUse(TransactionId)), "unknown:reference-in-use-self:2");

    [Test, Property("Req", "ACME-08")]
    public void ForSubmission_AnotherReferenceInUseNeverSentBefore_Fails() =>
        AssertKeys(Submission(new ReferenceInUse("other")), "anomaly:rrn-collision:payment", "failed:rrn-collision");

    [Test, Property("Req", "ACME-08")]
    public void ForSubmission_AnotherReferenceInUseAfterAPossibleSend_IsUnknown() =>
        AssertKeys(Submission(new ReferenceInUse("other"), reachedBefore: true), "anomaly:rrn-collision:payment", "unknown:rrn-collision:2");

    [TestCase(false, "failed:request-rejected")]
    [TestCase(true, "unknown:request-rejected:2")]
    [Property("Req", "DEC-04")]
    public void ForSubmission_Rejected_FailsOnlyIfNeverSentBefore(bool reachedBefore, string expected) =>
        AssertKeys(Submission(new Rejected("E01", "bad"), reachedBefore), "anomaly:request-rejected:payment", expected);

    [Test, Property("Req", "ACME-10")]
    public void ForSubmission_NotSent_ReleasesAfterRetryAfterWithNoEvent()
    {
        var handling = Submission(new NotSent(TimeSpan.FromSeconds(30)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(handling.Events, Is.Empty);
            Assert.That(handling.ReleaseAfter, Is.EqualTo(TimeSpan.FromSeconds(30)));
        }
    }

    [Test, Property("Req", "DEC-04")]
    public void ForSubmission_Misconfigured_ReleasesWithNoEvent()
    {
        var handling = Submission(new Misconfigured("E02"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(handling.Events, Is.Empty);
            Assert.That(handling.ReleaseAfter, Is.EqualTo(TimeSpan.Zero));
        }
    }

    [Test, Property("Req", "REQ-24")]
    public void ForSubmission_QueryOnlyOutcome_IsUnknown()
    {
        using (Assert.EnterMultipleScope())
        {
            AssertKeys(Submission(new Pending()), "unknown:unexpected-submit-result:2");
            AssertKeys(Submission(new NotFound()), "unknown:unexpected-submit-result:2");
        }
    }

    [Test, Property("Req", "ACME-12")]
    public void ForQuery_Outcome_IsKeyedByResponseCode()
    {
        var approved = OutcomeEventHelper.ForQuery(new Approved("00", null, null, null, 1999, null, null), Now)!;
        var declined = OutcomeEventHelper.ForQuery(new Declined("51", null, null, null, null), Now)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(approved.Source, Is.EqualTo(PaymentEventSource.Reconciler));
            Assert.That(approved.SourceEventKey, Is.EqualTo("rttq:00"));
            Assert.That(approved.AuthorisedAmount, Is.EqualTo(1999));
            Assert.That(declined.SourceEventKey, Is.EqualTo("rttq:51"));
        }
    }

    [Test, Property("Req", "ACME-12")]
    public void ForQuery_NoOutcome_AppendsNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(OutcomeEventHelper.ForQuery(new Pending(), Now), Is.Null);
            Assert.That(OutcomeEventHelper.ForQuery(new NotFound(), Now), Is.Null);
            Assert.That(OutcomeEventHelper.ForQuery(new Unknown("timeout"), Now), Is.Null);
        }
    }

    private static SubmissionHandling Submission(GatewayOutcome outcome, bool reachedBefore = false) =>
        OutcomeEventHelper.ForSubmission(outcome, TransactionId, attempt: 2, reachedBefore, Now);

    private static void AssertKeys(SubmissionHandling handling, params string[] expected) =>
        Assert.That(handling.Events.Select(e => e.SourceEventKey), Is.EqualTo(expected));
}
