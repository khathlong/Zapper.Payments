namespace Zapper.Payments.Domain.Entities;

public enum PaymentEventSource
{
    SyncResponse,
    PaymentAdvice,
    TransactionStatus,
    Reconciler,
    System,
}
