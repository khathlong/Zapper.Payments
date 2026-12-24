using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Outcomes;

namespace Zapper.Payments.Application.Interfaces.Acme;

/// <summary>Port to Acme Pay. Only the Worker registers an implementation.</summary>
public interface IAcmeClientService
{
    Task<GatewayOutcome> SubmitPaymentAsync(
        Payment payment,
        StoredCard card,
        SubMerchant subMerchant,
        CancellationToken cancellationToken);

    Task<GatewayOutcome> QueryTransactionAsync(Payment payment, CancellationToken cancellationToken);
}
