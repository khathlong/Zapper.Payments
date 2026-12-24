using Zapper.Payments.Application.Exceptions.Payments;
using Zapper.Payments.Application.Models.Payments;

namespace Zapper.Payments.Application.Interfaces.Payments;

public interface IPaymentQueryService
{
    /// <exception cref="PaymentNotFoundException">No payment has this ID.</exception>
    Task<PaymentResponse> GetAsync(string appPaymentId, CancellationToken cancellationToken);
}
