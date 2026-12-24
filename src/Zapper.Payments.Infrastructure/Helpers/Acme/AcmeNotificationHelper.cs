using System.Text.Json;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Infrastructure.Models.Acme;
using Zapper.Payments.Infrastructure.Models.Acme.Contracts;

namespace Zapper.Payments.Infrastructure.Helpers.Acme;

/// <summary>Spec 03 §5.2, top to bottom, first match wins. Anything not recognised is an anomaly.</summary>
public static class AcmeNotificationHelper
{
    /// <summary>The notification in our terms, or null when its fields cannot be read.</summary>
    public static MappedNotification? Map(
        InboxSource source, string dedupeKey, string payload, DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var json = payload.TrimStart('\uFEFF');

        try
        {
            return source == InboxSource.PaymentAdvice
                ? JsonSerializer.Deserialize<PaymentAdviceNotification>(json, AcmeJsonHelper.PascalCase) is { } advice
                    ? MapAdvice(advice, dedupeKey, receivedAt)
                    : null
                : JsonSerializer.Deserialize<TransactionStatusNotification>(json, AcmeJsonHelper.CamelCase) is { } status
                    ? MapStatus(status, dedupeKey, receivedAt)
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static MappedNotification MapAdvice(
        PaymentAdviceNotification advice, string dedupeKey, DateTimeOffset receivedAt)
    {
        var transactionAt = SastClockHelper.Parse(advice.TransactionDateTime);
        var paymentEvent = new PaymentEvent
        {
            EventType = PaymentEventType.Anomaly,
            Source = PaymentEventSource.PaymentAdvice,
            SourceEventKey = EventKeyHelper.PaymentAdvice(dedupeKey),
            OccurredAt = transactionAt ?? receivedAt,
        };

        if (advice.RequestType != "Payment")
        {
            paymentEvent.Reason = "unexpected-request-type";
        }
        else if (advice.TransactionStatus is not ("Success" or "Failure"))
        {
            paymentEvent.Reason = "unexpected-status";
        }
        else if (string.IsNullOrEmpty(advice.ResponseCode))
        {
            paymentEvent.Reason = "missing-response-code";
        }
        else
        {
            var approved = advice.ResponseCode == "00";
            paymentEvent.EventType = approved ? PaymentEventType.Approved : PaymentEventType.Declined;
            paymentEvent.ResponseCode = Truncate(advice.ResponseCode, 3);
            paymentEvent.ResponseSource = Truncate(advice.ResponseSource, 50);
            paymentEvent.AcmeTransactionAt = transactionAt;

            if (approved)
            {
                // The requested amount: an Advice never says what was authorised (DEC-15).
                paymentEvent.Amount = advice.Amount;
                paymentEvent.AuthCode = Truncate(advice.AuthCode, 6);
                paymentEvent.ReconId = Truncate(advice.ReconID, 50);
            }
        }

        return new MappedNotification(
            advice.TransactionID, OrderNumber: null, advice.MerchantID, advice.CurrencyCode, paymentEvent);
    }

    private static MappedNotification MapStatus(
        TransactionStatusNotification status, string dedupeKey, DateTimeOffset receivedAt)
    {
        var paymentEvent = new PaymentEvent
        {
            EventType = PaymentEventType.Anomaly,
            Source = PaymentEventSource.TransactionStatus,
            SourceEventKey = EventKeyHelper.TransactionStatus(dedupeKey),
            OccurredAt = SastClockHelper.Parse(status.TransactionDateTime) ?? receivedAt,
        };

        if (status.TransactionType is not ("Reversal" or "Refund"))
        {
            paymentEvent.Reason = "unexpected-transaction-type";
        }
        else if (status.TransactionAmount is not > 0)
        {
            paymentEvent.Reason = "invalid-adjustment-amount";
        }
        else
        {
            var applied = status is { IsApproved: true, TxResultCode: "00" };
            paymentEvent.EventType = status.TransactionType == "Reversal"
                ? applied ? PaymentEventType.Reversed : PaymentEventType.ReversalNotApplied
                : applied ? PaymentEventType.Refunded : PaymentEventType.RefundNotApplied;
            paymentEvent.Amount = status.TransactionAmount;
        }

        return new MappedNotification(
            TransactionId: null, status.Rrn, MerchantId: null, status.CurrencyCode, paymentEvent);
    }

    private static string? Truncate(string? value, int length) =>
        string.IsNullOrEmpty(value) ? null : value.Length > length ? value[..length] : value;
}
