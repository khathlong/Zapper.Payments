using Acme.Stub.Helpers;
using Acme.Stub.Interfaces;
using Acme.Stub.Models;

namespace Acme.Stub.Services;

/// <summary>In memory: restarting the stub forgets everything.</summary>
public sealed class TransactionStoreService : ITransactionStoreService
{
    private static readonly TimeSpan ReplayWindow = TimeSpan.FromHours(24);

    private readonly Lock gate = new();
    private readonly Dictionary<string, Transaction> byTransactionId = [];
    private readonly Dictionary<string, Transaction> byRrn = [];
    private readonly Dictionary<string, int> submissions = [];
    private readonly Dictionary<string, int> adviceDeliveries = [];

    /// <summary>Counts a request for this ID and returns its number, starting at 1.</summary>
    public int CountSubmission(string transactionId) => Increment(submissions, transactionId);

    public void CountAdviceDelivery(string transactionId) => Increment(adviceDeliveries, transactionId);

    public (int Submissions, int AdviceDeliveries) Counts(string transactionId)
    {
        lock (gate)
        {
            return (submissions.GetValueOrDefault(transactionId), adviceDeliveries.GetValueOrDefault(transactionId));
        }
    }

    /// <summary>Returns the transaction holding this id or RRN; <c>Added</c> is true when it is the new one.</summary>
    public (Transaction Transaction, bool Added) GetOrAdd(Transaction candidate, DateTimeOffset now)
    {
        var transactionId = candidate.Request.TransactionID!;
        var rrn = RrnHelper.Rrn(candidate.Request.OrderNumber!);

        lock (gate)
        {
            if (byTransactionId.TryGetValue(transactionId, out var existing) && now - existing.StoredAt < ReplayWindow)
            {
                return (existing, false);
            }

            if (byRrn.TryGetValue(rrn, out var holder) && holder.Request.TransactionID != transactionId)
            {
                return (holder, false);
            }

            byTransactionId[transactionId] = candidate;
            byRrn[rrn] = candidate;
            return (candidate, true);
        }
    }

    public Transaction? Find(string? transactionId, string? orderNumber)
    {
        lock (gate)
        {
            if (!string.IsNullOrEmpty(transactionId))
            {
                return byTransactionId.GetValueOrDefault(transactionId);
            }

            return string.IsNullOrEmpty(orderNumber) ? null : byRrn.GetValueOrDefault(RrnHelper.Rrn(orderNumber));
        }
    }

    private int Increment(Dictionary<string, int> counts, string key)
    {
        lock (gate)
        {
            return counts[key] = counts.GetValueOrDefault(key) + 1;
        }
    }
}
