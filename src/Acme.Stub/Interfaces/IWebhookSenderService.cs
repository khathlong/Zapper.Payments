using Acme.Stub.Contracts.Webhooks;

namespace Acme.Stub.Interfaces;

public interface IWebhookSenderService
{
    Task<bool> SendAdviceAsync(PaymentAdviceRequest advice, Action onPost, CancellationToken cancellationToken);

    Task<bool> SendStatusAsync(TransactionStatusRequest status, CancellationToken cancellationToken);
}
