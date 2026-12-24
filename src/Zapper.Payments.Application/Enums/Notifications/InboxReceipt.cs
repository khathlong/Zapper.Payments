namespace Zapper.Payments.Application.Enums.Notifications;

/// <summary>What became of a received notification. All three are acknowledged to the sender.</summary>
public enum InboxReceipt
{
    Stored,
    Duplicate,
    Parked,
}
