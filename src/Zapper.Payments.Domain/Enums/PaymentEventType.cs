namespace Zapper.Payments.Domain.Enums;

public enum PaymentEventType
{
    Created,
    Submitted,
    Approved,
    Declined,
    Unknown,
    Expired,
    Failed,
    Reversed,
    Refunded,
    ReversalNotApplied,
    RefundNotApplied,
    Anomaly,
}
