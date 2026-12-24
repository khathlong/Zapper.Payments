using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Infrastructure.Models.Acme.Contracts;

namespace Zapper.Payments.Infrastructure.Interfaces.Acme;

public interface IAcmePaymentRequestBuilderService
{
    AcmePaymentRequest Build(Payment payment, StoredCard card, SubMerchant subMerchant);
}
