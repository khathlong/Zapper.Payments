using Zapper.Payments.Application.Enums.Notifications;
using Zapper.Payments.Application.Exceptions.Notifications;

namespace Zapper.Payments.Application.Interfaces.Notifications;

public interface IWebhookInboxService
{
    /// <summary>Stores an authenticated notification exactly as received, returning once it is committed.</summary>
    /// <exception cref="WebhookInboxUnavailableException">It was not stored; the sender must send it again.</exception>
    Task<InboxReceipt> StoreAsync(
        WebhookSource source,
        ReadOnlyMemory<byte> rawBody,
        string? traceParent,
        CancellationToken cancellationToken);
}
