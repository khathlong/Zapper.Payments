using Zapper.Payments.Infrastructure.Helpers.Acme;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class SastClockHelperTests
{
    private static readonly DateTimeOffset Utc = new(2026, 12, 21, 11, 56, 36, 533, TimeSpan.Zero);

    [Test, Property("Req", "ACME-04")]
    public void Format_Utc_IsSastWithoutOffset() =>
        Assert.That(SastClockHelper.Format(Utc), Is.EqualTo("2026-12-21T13:56:36.533"));

    [Test, Property("Req", "ACME-04")]
    public void Parse_Sast_IsUtc() =>
        Assert.That(SastClockHelper.Parse("2026-12-21T13:56:36.533"), Is.EqualTo(Utc).And.Property("Offset").EqualTo(TimeSpan.Zero));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not a date")]
    [Property("Req", "ACME-04")]
    public void Parse_Unreadable_IsNull(string? value) => Assert.That(SastClockHelper.Parse(value), Is.Null);
}
