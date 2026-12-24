using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;

namespace Zapper.Payments.UnitTests.Domain;

internal static class PaymentEventFactory
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

    public static PaymentEvent Created() => Event(PaymentEventType.Created, PaymentEventSource.System, EventKeyHelper.Created(), 0);

    public static PaymentEvent Submitted(int attempt = 1) =>
        Event(PaymentEventType.Submitted, PaymentEventSource.System, EventKeyHelper.Submitted(attempt), attempt);

    public static PaymentEvent Approved(
        PaymentEventSource source,
        long? authorised = null,
        long? amount = null,
        int second = 2)
    {
        var approved = Event(PaymentEventType.Approved, source, Key(source, "00"), second);
        approved.ResponseCode = "00";
        approved.AuthorisedAmount = authorised;
        approved.Amount = amount;
        return approved;
    }

    public static PaymentEvent Declined(PaymentEventSource source, string code, string? message = null, int second = 2)
    {
        var declined = Event(PaymentEventType.Declined, source, Key(source, code), second);
        declined.ResponseCode = code;
        declined.ClientMessage = message;
        return declined;
    }

    public static PaymentEvent Refunded(long amount, string uuid = "refund-1", int second = 3) =>
        Adjustment(PaymentEventType.Refunded, amount, uuid, second);

    public static PaymentEvent Reversed(long amount, string uuid = "reversal-1", int second = 3) =>
        Adjustment(PaymentEventType.Reversed, amount, uuid, second);

    public static PaymentEvent Event(PaymentEventType type, PaymentEventSource source, string key, int second) =>
        new()
        {
            EventType = type,
            Source = source,
            SourceEventKey = key,
            OccurredAt = Start.AddSeconds(second),
        };

    private static PaymentEvent Adjustment(PaymentEventType type, long amount, string uuid, int second)
    {
        var adjustment = Event(type, PaymentEventSource.TransactionStatus, EventKeyHelper.TransactionStatus(uuid), second);
        adjustment.Amount = amount;
        return adjustment;
    }

    private static string Key(PaymentEventSource source, string code) => source switch
    {
        PaymentEventSource.PaymentAdvice => EventKeyHelper.PaymentAdvice($"tx|SALE|{code}|1"),
        PaymentEventSource.Reconciler => EventKeyHelper.Reconciler(code),
        _ => EventKeyHelper.SyncResponse(1),
    };
}
