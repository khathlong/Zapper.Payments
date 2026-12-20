namespace Zapper.Payments.Domain.Entities;

public enum PaymentStatus
{
    Pending,
    Submitted,
    Approved,
    Declined,
    Unknown,
    Failed,
    Reversed,
    PartiallyRefunded,
    Refunded,
    RequiresAttention,
}
