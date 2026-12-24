using Acme.Stub.Contracts.Webhooks;

namespace Acme.Stub.Interfaces;

public interface IStatusEventStoreService
{
    TransactionStatusRequest GetOrAdd(TransactionStatusRequest status);
}
