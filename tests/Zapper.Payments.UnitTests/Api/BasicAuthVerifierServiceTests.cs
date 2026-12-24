using System.Text;
using Microsoft.Extensions.Options;
using Zapper.Payments.Api.Options;
using Zapper.Payments.Api.Services.Security;
using ReqAttribute = NUnit.Framework.PropertyAttribute;

namespace Zapper.Payments.UnitTests.Api;

[TestFixture]
public sealed class BasicAuthVerifierServiceTests
{
    private static BasicAuthVerifierService Verifier(string? previous = null) => new(Options.Create(new WebhookOptions
    {
        AdviceUsername = "acme-advice",
        AdvicePassword = "current",
        AdvicePasswordPrevious = previous,
    }));

    private static string Header(string credentials) =>
        "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials));

    [Test, Req("Req", "ACME-14")]
    public void IsValid_CurrentPassword_IsAccepted() =>
        Assert.That(Verifier().IsValid(Header("acme-advice:current")), Is.True);

    [Test, Req("Req", "DEC-07")]
    public void IsValid_PreviousPasswordDuringRotation_IsAccepted() =>
        Assert.That(Verifier("old").IsValid(Header("acme-advice:old")), Is.True);

    [TestCase("")]
    [TestCase(null)]
    [Req("Req", "DEC-07")]
    public void IsValid_NoPreviousPassword_RejectsAnEmptyOne(string? previous) =>
        Assert.That(Verifier(previous).IsValid(Header("acme-advice:")), Is.False);

    [TestCase(null)]
    [TestCase("Bearer abc")]
    [TestCase("Basic not-base64!")]
    [Req("Req", "ACME-14")]
    public void IsValid_MissingOrMalformedHeader_IsRejected(string? header) =>
        Assert.That(Verifier().IsValid(header), Is.False);

    [TestCase("acme-advice:wrong")]
    [TestCase("someone:current")]
    [Req("Req", "ACME-14")]
    public void IsValid_WrongCredentials_AreRejected(string credentials) =>
        Assert.That(Verifier("old").IsValid(Header(credentials)), Is.False);
}
