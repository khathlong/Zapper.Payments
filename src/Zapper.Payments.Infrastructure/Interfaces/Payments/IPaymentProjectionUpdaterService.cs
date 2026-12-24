using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Interfaces.Payments;

internal interface IPaymentProjectionUpdaterService
{
    Task ApplyAsync(Payment payment, IReadOnlyCollection<PaymentEvent> newEvents, CancellationToken cancellationToken);
}
