using Zapper.Payments.Infrastructure.Helpers.Payments;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class RequestHashHelperTests
{
    [Test, Property("Req", "REQ-19"), Property("Req", "DEC-06")]
    public void Compute_SameRequest_GivesTheSameLowercaseSha256()
    {
        // SHA-256 of ["cust-001","ZAP0004182",1999,"ZAR"].
        var expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            """["cust-001","ZAP0004182",1999,"ZAR"]"""u8));

        Assert.That(RequestHashHelper.Compute("cust-001", "ZAP0004182", 1999), Is.EqualTo(expected));
    }

    [Test, Property("Req", "DEC-06")]
    public void Compute_SeparatorsInsideValues_CannotBeConfused() =>
        Assert.That(
            RequestHashHelper.Compute("a|b", "c", 1),
            Is.Not.EqualTo(RequestHashHelper.Compute("a", "b|c", 1)));

    [Test, Property("Req", "DEC-06")]
    public void Compute_DifferentAmount_GivesADifferentHash() =>
        Assert.That(
            RequestHashHelper.Compute("c", "s", 1),
            Is.Not.EqualTo(RequestHashHelper.Compute("c", "s", 2)));
}
