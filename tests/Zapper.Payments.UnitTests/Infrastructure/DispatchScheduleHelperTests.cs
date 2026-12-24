using System.ComponentModel.DataAnnotations;
using Zapper.Payments.Infrastructure.Helpers.Payments;
using Zapper.Payments.Infrastructure.Options;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class DispatchScheduleHelperTests
{
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(3, 5)]
    [TestCase(4, 10)]
    [TestCase(5, 30)]
    [TestCase(9, 30)]
    [Property("Req", "ACME-10")]
    public void ReleaseDelay_ByClaim_BacksOff(int claimCount, int seconds) =>
        Assert.That(
            DispatchScheduleHelper.ReleaseDelay(claimCount, TimeSpan.Zero),
            Is.EqualTo(TimeSpan.FromSeconds(seconds)));

    [Test, Property("Req", "ACME-10")]
    public void ReleaseDelay_LongerRetryAfter_Wins() =>
        Assert.That(
            DispatchScheduleHelper.ReleaseDelay(1, TimeSpan.FromSeconds(30)),
            Is.EqualTo(TimeSpan.FromSeconds(30)));

    [TestCase(1, 10)]
    [TestCase(2, 30)]
    [TestCase(3, 60)]
    [TestCase(4, 300)]
    [TestCase(5, 900)]
    [TestCase(6, 3600)]
    [TestCase(40, 3600)]
    [Property("Req", "ACME-13")]
    public void QueryDelay_ByAttempt_BacksOffToHourly(int attempts, int seconds) =>
        Assert.That(DispatchScheduleHelper.QueryDelay(attempts), Is.EqualTo(TimeSpan.FromSeconds(seconds)));

    [TestCase(4, 9, false)]
    [TestCase(5, 1, true)]
    [TestCase(0, 10, true)]
    [Property("Req", "DEC-04")]
    public void AttemptsExhausted_AtFiveSendsOrTenClaims(int attempts, int claims, bool expected) =>
        Assert.That(DispatchScheduleHelper.AttemptsExhausted(attempts, claims), Is.EqualTo(expected));

    [Test, Property("Req", "ACME-07")]
    public void ExpirySeconds_NearAcmesReplayWindow_IsRejected()
    {
        var options = new SubmissionOptions { ExpirySeconds = 23 * 3600 };

        Assert.That(
            Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true),
            Is.False);
    }
}
