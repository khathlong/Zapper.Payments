using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Outcomes;

namespace Zapper.Payments.Application.Payments;

/// <summary>Port to Acme Pay. Only the Worker registers an implementation.</summary>
public interface IAcmeClient
{
    Task<SubmissionOutcome> SubmitPaymentAsync(
        Payment payment,
        SubMerchant subMerchant,
        StoredCard card,
        CancellationToken cancellationToken);

    Task<SubmissionOutcome> QueryTransactionAsync(string transactionId, CancellationToken cancellationToken);
}
