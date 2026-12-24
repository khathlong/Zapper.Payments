using Zapper.Payments.Application.Models.Notifications;

namespace Zapper.Payments.Application.Interfaces.Notifications;

public interface IInboxProcessorService
{
    /// <summary>Claims due notifications and applies them to their payments.</summary>
    Task<InboxBatchResult> ProcessBatchAsync(int batchSize, CancellationToken cancellationToken);
}
