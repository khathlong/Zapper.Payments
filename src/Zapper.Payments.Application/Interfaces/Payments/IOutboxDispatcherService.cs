using Zapper.Payments.Application.Models.Payments;

namespace Zapper.Payments.Application.Interfaces.Payments;

/// <summary>Sends accepted payments to Acme. Only the Worker registers an implementation.</summary>
public interface IOutboxDispatcherService
{
    /// <summary>Claims up to <paramref name="batchSize"/> due outbox rows for <paramref name="lease"/> and handles them.</summary>
    Task<DispatchBatchResult> DispatchBatchAsync(int batchSize, TimeSpan lease, CancellationToken cancellationToken);
}
