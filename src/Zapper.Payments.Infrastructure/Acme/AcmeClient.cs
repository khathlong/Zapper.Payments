using Zapper.Payments.Application.Payments;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Outcomes;

namespace Zapper.Payments.Infrastructure.Acme;

/// <summary>Typed client. The base address, bearer token and resilience pipeline are set at registration.</summary>
public sealed class AcmeClient(HttpClient httpClient) : IAcmeClient
{
    public Task<SubmissionOutcome> SubmitPaymentAsync(
        Payment payment,
        SubMerchant subMerchant,
        StoredCard card,
        CancellationToken cancellationToken) =>
        throw new NotImplementedException($"Implemented with its spec; POSTs to {httpClient.BaseAddress}api/payment.");

    public Task<SubmissionOutcome> QueryTransactionAsync(string transactionId, CancellationToken cancellationToken) =>
        throw new NotImplementedException("Implemented with its spec.");
}
