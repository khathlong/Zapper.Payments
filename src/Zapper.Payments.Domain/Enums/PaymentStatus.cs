namespace Zapper.Payments.Domain.Enums;

public enum PaymentStatus
{
    Pending,
    Submitted,
    Unknown,
    Approved,
    Declined,
    Failed,
    Reversed,
    PartiallyRefunded,
    Refunded,
}
