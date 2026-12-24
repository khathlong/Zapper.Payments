using Microsoft.Extensions.Options;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Interfaces.Acme;
using Zapper.Payments.Infrastructure.Models.Acme.Contracts;
using Zapper.Payments.Infrastructure.Options;

namespace Zapper.Payments.Infrastructure.Services.Acme;

public sealed class AcmePaymentRequestBuilderService(
    ICardAcceptorNameFormatterService nameFormatter,
    IOptions<AcmeClientOptions> options,
    TimeProvider timeProvider) : IAcmePaymentRequestBuilderService
{
    public AcmePaymentRequest Build(Payment payment, StoredCard card, SubMerchant subMerchant)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(subMerchant);

        var header = new MessageHeader(
            SastClockHelper.Format(timeProvider.GetUtcNow()), Guid.CreateVersion7().ToString(), "App");

        return new AcmePaymentRequest(header, new PaymentRequest(
            options.Value.MerchantId,
            payment.TransactionId,
            payment.OrderNumber,
            payment.Amount,
            payment.CurrencyCode,
            "CardNotPresent",
            new CardRequest(card.Token),
            "CIT",
            subMerchant.Id,
            subMerchant.MerchantCategoryCode,
            nameFormatter.Format(
                options.Value.FacilitatorName,
                subMerchant.TradingName,
                subMerchant.City,
                subMerchant.Region,
                subMerchant.Country),
            card.Email));
    }
}
