using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Domain.Helpers.Payments;

/// <summary>Which source decides when outcomes disagree: Payment Advice, then reconciler, then synchronous response.</summary>
public static class SourcePrecedenceHelper
{
    /// <summary>Higher wins.</summary>
    public static int Rank(PaymentEventSource source) => source switch
    {
        PaymentEventSource.PaymentAdvice => 3,
        PaymentEventSource.Reconciler => 2,
        PaymentEventSource.SyncResponse => 1,
        _ => 0,
    };
}
