using Acme.Stub.Models;

namespace Acme.Stub.Interfaces;

public interface ITransactionStoreService
{
    int CountSubmission(string transactionId);

    void CountAdviceDelivery(string transactionId);

    (int Submissions, int AdviceDeliveries) Counts(string transactionId);

    (Transaction Transaction, bool Added) GetOrAdd(Transaction candidate, DateTimeOffset now);

    Transaction? Find(string? transactionId, string? orderNumber);
}
