using System.Collections.Concurrent;
using Acme.Stub.Contracts.Webhooks;
using Acme.Stub.Interfaces;

namespace Acme.Stub.Services;

/// <summary>Remembers each status event, so that a redelivery repeats the identical body.</summary>
public sealed class StatusEventStoreService : IStatusEventStoreService
{
    private readonly ConcurrentDictionary<string, TransactionStatusRequest> events = new(StringComparer.Ordinal);

    public TransactionStatusRequest GetOrAdd(TransactionStatusRequest status) =>
        events.GetOrAdd(status.TransactionUuid, status);
}
