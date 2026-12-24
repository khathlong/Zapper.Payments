using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Outcomes;

namespace Zapper.Payments.IntegrationTests.Dispatch;

/// <summary>Stops the dispatcher once after a call returns, before its outcome is committed.</summary>
internal sealed class CrashingAcmeClient(IAcmeClientService inner, CancellationTokenSource crash, List<GatewayOutcome> outcomes)
    : IAcmeClientService
{
    public async Task<GatewayOutcome> SubmitPaymentAsync(
        Payment payment, StoredCard card, SubMerchant subMerchant, CancellationToken cancellationToken)
    {
        var outcome = await inner.SubmitPaymentAsync(payment, card, subMerchant, cancellationToken);
        outcomes.Add(outcome);
        if (outcomes.Count == 1)
        {
            await crash.CancelAsync();
        }

        return outcome;
    }

    public Task<GatewayOutcome> QueryTransactionAsync(Payment payment, CancellationToken cancellationToken) =>
        inner.QueryTransactionAsync(payment, cancellationToken);
}
