using Zapper.Payments.Infrastructure.Helpers.Notifications;
using ReqAttribute = NUnit.Framework.PropertyAttribute;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class InboxScheduleHelperTests
{
    [TestCase(1, 5)]
    [TestCase(2, 15)]
    [TestCase(3, 60)]
    [TestCase(4, 300)]
    [TestCase(5, 900)]
    [TestCase(6, 3600)]
    [TestCase(30, 3600)]
    [Req("Req", "REQ-21")]
    public void RetryDelay_GrowsThenStaysHourly(int attempts, int seconds) =>
        Assert.That(InboxScheduleHelper.RetryDelay(attempts), Is.EqualTo(TimeSpan.FromSeconds(seconds)));
}
