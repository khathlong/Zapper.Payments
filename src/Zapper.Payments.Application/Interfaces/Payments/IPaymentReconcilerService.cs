using Zapper.Payments.Application.Models.Payments;

namespace Zapper.Payments.Application.Interfaces.Payments;

/// <summary>Asks Acme what happened to payments with no settled outcome. It never submits.</summary>
public interface IPaymentReconcilerService
{
    Task<ReconcileBatchResult> ReconcileBatchAsync(int batchSize, CancellationToken cancellationToken);
}
