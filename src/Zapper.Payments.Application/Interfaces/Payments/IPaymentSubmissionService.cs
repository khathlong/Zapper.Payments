using Zapper.Payments.Application.Exceptions.Payments;
using Zapper.Payments.Application.Models.Payments;

namespace Zapper.Payments.Application.Interfaces.Payments;

public interface IPaymentSubmissionService
{
    /// <summary>Records a payment for sending, once per app payment ID. It never calls Acme.</summary>
    /// <exception cref="DuplicatePaymentConflictException">The ID was used for a different request.</exception>
    /// <exception cref="UnknownCustomerException">No active card for the customer.</exception>
    /// <exception cref="UnknownSubMerchantException">No such sub-merchant.</exception>
    Task<SubmissionResult> SubmitAsync(SubmitPaymentRequest request, CancellationToken cancellationToken);
}
