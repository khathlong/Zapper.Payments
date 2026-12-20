using Acme.Stub.Contracts;

namespace Acme.Stub.Scenarios;

public sealed record Transaction(
    PaymentRequest Request,
    PaymentResponse Outcome,
    DateTimeOffset StoredAt,
    DateTimeOffset ResolvesAt);

/// <summary>In memory: restarting the stub forgets everything.</summary>
public sealed class TransactionStore
{
    private static readonly TimeSpan ReplayWindow = TimeSpan.FromHours(24);

    private readonly Lock gate = new();
    private readonly Dictionary<string, Transaction> byTransactionId = [];
    private readonly Dictionary<string, Transaction> byRrn = [];
    private readonly HashSet<string> rateLimitedOnce = [];

    public static string Rrn(string orderNumber) => orderNumber.Length > 12 ? orderNumber[..12] : orderNumber;

    public bool IsFirstAttempt(string transactionId)
    {
        lock (gate)
        {
            return rateLimitedOnce.Add(transactionId);
        }
    }

    /// <summary>Returns the transaction holding this id or RRN; <c>Added</c> is true when it is the new one.</summary>
    public (Transaction Transaction, bool Added) GetOrAdd(Transaction candidate, DateTimeOffset now)
    {
        var transactionId = candidate.Request.TransactionID!;
        var rrn = Rrn(candidate.Request.OrderNumber!);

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

            return string.IsNullOrEmpty(orderNumber) ? null : byRrn.GetValueOrDefault(Rrn(orderNumber));
        }
    }
}
