using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Zapper.Payments.Infrastructure.Configuration;
using Zapper.Payments.Infrastructure.Security;
using ReqAttribute = NUnit.Framework.PropertyAttribute;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class HmacSignatureVerifierTests
{
    // The worked example from the brief's appendix.
    private const string Secret = "k7Qf2mZr9XpL4vNcA8sTgH3wYbE6dJ5u";
    private const string Signature = "KURAJlPrV3BWvWzsGBgr0EzClUSfu3itG62dM5Lqy/Y=";
    private const string Body =
        """{"transactionUUID":"7f3a9c12-4b8e-4d21-9f0a-6c5e2d81b4a7","transactionType":"Reversal","transactionDateTime":"2026-03-04T08:02:11.417","rrn":"MR43851259","transactionAmount":1999,"currencyCode":"ZAR","txResultCode":"00","isApproved":true}""";

    private static HmacSignatureVerifier Verifier(string current, string? previous = null) =>
        new(Options.Create(new WebhookOptions { WebhookSecret = current, WebhookSecretPrevious = previous }));

    [Test, Req("Req", "REQ-SETUP")]
    public void Accepts_the_appendix_worked_example() =>
        Assert.That(Verifier(Secret).IsValid(Encoding.UTF8.GetBytes(Body), Signature), Is.True);

    [Test, Req("Req", "REQ-SETUP")]
    public void Accepts_the_previous_secret_during_rotation() =>
        Assert.That(Verifier("new-secret", Secret).IsValid(Encoding.UTF8.GetBytes(Body), Signature), Is.True);

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not base64")]
    [TestCase("c2hvcnQ=")]
    [Req("Req", "REQ-SETUP")]
    public void Rejects_a_missing_or_malformed_signature(string? signature) =>
        Assert.That(Verifier(Secret).IsValid(Encoding.UTF8.GetBytes(Body), signature), Is.False);

    // The NUnit analyser does not know that FsCheck supplies the argument.
#pragma warning disable NUnit1027
    [FsCheck.NUnit.Property, Req("Req", "REQ-SETUP")]
    public bool A_changed_body_is_rejected(byte[] body)
#pragma warning restore NUnit1027
    {
        var signature = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), body));

        return Verifier(Secret).IsValid(body, signature)
            && !Verifier(Secret).IsValid([.. body, 0], signature);
    }
}
