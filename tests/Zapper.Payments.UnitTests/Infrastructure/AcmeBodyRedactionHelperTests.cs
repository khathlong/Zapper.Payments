using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Models.Acme.Contracts;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class AcmeBodyRedactionHelperTests
{
    [TestCase("tok_live_abcd1234", "jane.doe@example.com", "****1234", "j***@example.com")]
    [TestCase("abcd", "not-an-email", "****", "***")]
    [Property("Req", "REQ-29")]
    public void Redact_TokenAndEmail_AreMasked(string token, string email, string maskedToken, string maskedEmail)
    {
        var request = new AcmePaymentRequest(
            new MessageHeader("2026-12-21T12:00:00.000", "1", "App"),
            new PaymentRequest("m", "t", "o", 1, "ZAR", "CardNotPresent", new CardRequest(token), "CIT", "s", "5812", "n", email));

        var redacted = AcmeBodyRedactionHelper.Redact(request).PaymentRequest;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(redacted.Card.Token, Is.EqualTo(maskedToken));
            Assert.That(redacted.Email, Is.EqualTo(maskedEmail));
        }
    }
}
