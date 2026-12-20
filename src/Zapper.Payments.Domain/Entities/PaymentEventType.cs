namespace Zapper.Payments.Domain.Entities;

public enum PaymentEventType
{
    Submitted,
    Approved,
    Declined,
    Unknown,
    Expired,
    Reversed,
    Refunded,
    Anomaly,
}
