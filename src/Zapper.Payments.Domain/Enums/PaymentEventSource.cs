namespace Zapper.Payments.Domain.Enums;

public enum PaymentEventSource
{
    SyncResponse,
    PaymentAdvice,
    TransactionStatus,
    Reconciler,
    System,
}
