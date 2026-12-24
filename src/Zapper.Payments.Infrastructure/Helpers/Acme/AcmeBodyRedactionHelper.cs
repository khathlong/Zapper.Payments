using Zapper.Payments.Infrastructure.Models.Acme.Contracts;

namespace Zapper.Payments.Infrastructure.Helpers.Acme;

/// <summary>Masks the card token and e-mail address before a request is stored.</summary>
public static class AcmeBodyRedactionHelper
{
    public static AcmePaymentRequest Redact(AcmePaymentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var payment = request.PaymentRequest;
        return request with
        {
            PaymentRequest = payment with
            {
                Card = new CardRequest(MaskToken(payment.Card.Token)),
                Email = payment.Email is null ? null : MaskEmail(payment.Email),
            },
        };
    }

    // A token of four characters or fewer would be shown whole.
    private static string MaskToken(string token) => token.Length > 4 ? "****" + token[^4..] : "****";

    private static string MaskEmail(string email)
    {
        var at = email.LastIndexOf('@');
        return at > 0 ? $"{email[0]}***{email[at..]}" : "***";
    }
}
