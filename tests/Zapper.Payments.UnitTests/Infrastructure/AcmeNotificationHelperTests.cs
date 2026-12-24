using System.Text.Json.Nodes;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Models.Acme;
using ReqAttribute = NUnit.Framework.PropertyAttribute;

namespace Zapper.Payments.UnitTests.Infrastructure;

/// <summary>Every row of both mapping tables in spec 03 §5.2.</summary>
[TestFixture]
public sealed class AcmeNotificationHelperTests
{
    private static readonly DateTimeOffset Received = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static JsonObject Advice() => new()
    {
        ["RequestType"] = "Payment",
        ["MerchantID"] = "merchant-1",
        ["TransactionID"] = "t-1",
        ["TransactionDateTime"] = "2026-12-21T10:30:00.000",
        ["ReconID"] = "MR1",
        ["Amount"] = 1999,
        ["CurrencyCode"] = "ZAR",
        ["TransactionStatus"] = "Success",
        ["ResponseSource"] = "Acquirer",
        ["ResponseCode"] = "00",
        ["AuthCode"] = "123456",
        ["StubVersion"] = "2",
    };

    private static JsonObject Status() => new()
    {
        ["transactionUUID"] = "u-1",
        ["transactionType"] = "Refund",
        ["transactionDateTime"] = "2026-12-21T10:30:00.000",
        ["rrn"] = "ZP0000000001",
        ["transactionAmount"] = 500,
        ["currencyCode"] = "ZAR",
        ["txResultCode"] = "00",
        ["isApproved"] = true,
        ["stubVersion"] = "2",
    };

    private static MappedNotification Map(InboxSource source, JsonObject payload) =>
        AcmeNotificationHelper.Map(source, "key", payload.ToJsonString(), Received)!;

    private static JsonObject With(JsonObject payload, string field, JsonNode? value)
    {
        payload[field] = value;
        return payload;
    }

    [Test, Req("Req", "DEC-15"), Req("Req", "ACME-05")]
    public void Map_ApprovedAdvice_CarriesTheRequestedAmountButNoAuthorisedAmount()
    {
        var mapped = Map(InboxSource.PaymentAdvice, Advice());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapped.TransactionId, Is.EqualTo("t-1"));
            Assert.That(mapped.OrderNumber, Is.Null);
            Assert.That(mapped.MerchantId, Is.EqualTo("merchant-1"));
            Assert.That(mapped.CurrencyCode, Is.EqualTo("ZAR"));
            Assert.That(mapped.Event.EventType, Is.EqualTo(PaymentEventType.Approved));
            Assert.That(mapped.Event.Source, Is.EqualTo(PaymentEventSource.PaymentAdvice));
            Assert.That(mapped.Event.SourceEventKey, Is.EqualTo("advice:key"));
            Assert.That(mapped.Event.Amount, Is.EqualTo(1999));
            Assert.That(mapped.Event.AuthorisedAmount, Is.Null);
            Assert.That(mapped.Event.AuthCode, Is.EqualTo("123456"));
            Assert.That(mapped.Event.ReconId, Is.EqualTo("MR1"));
            Assert.That(mapped.Event.ResponseSource, Is.EqualTo("Acquirer"));
            Assert.That(mapped.Event.ClientMessage, Is.Null);
            Assert.That(mapped.Event.OccurredAt, Is.EqualTo(new DateTimeOffset(2026, 12, 21, 8, 30, 0, TimeSpan.Zero)));
        }
    }

    [TestCase("RequestType", "Capture", "unexpected-request-type")]
    [TestCase("TransactionStatus", "Other", "unexpected-status")]
    [TestCase("ResponseCode", "", "missing-response-code")]
    [TestCase("ResponseCode", null, "missing-response-code")]
    [Req("Req", "ACME-14")]
    public void Map_UnexpectedAdvice_IsAnAnomaly(string field, string? value, string reason)
    {
        var mapped = Map(InboxSource.PaymentAdvice, With(Advice(), field, value));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapped.Event.EventType, Is.EqualTo(PaymentEventType.Anomaly));
            Assert.That(mapped.Event.Reason, Is.EqualTo(reason));
            Assert.That(mapped.Event.SourceEventKey, Is.EqualTo("advice:key"));
        }
    }

    [Test, Req("Req", "ACME-14")]
    public void Map_AdviceMatchingTwoRows_TakesTheFirst() =>
        Assert.That(
            Map(InboxSource.PaymentAdvice, With(With(Advice(), "RequestType", "Capture"), "ResponseCode", null))
                .Event.Reason,
            Is.EqualTo("unexpected-request-type"));

    [TestCase("Success", "51")]
    [TestCase("Failure", "91")]
    [Req("Req", "ACME-14")]
    public void Map_AnyOtherCode_IsADecline(string status, string code)
    {
        var payload = With(With(Advice(), "TransactionStatus", status), "ResponseCode", code);

        var mapped = Map(InboxSource.PaymentAdvice, payload);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapped.Event.EventType, Is.EqualTo(PaymentEventType.Declined));
            Assert.That(mapped.Event.ResponseCode, Is.EqualTo(code));
            Assert.That(mapped.Event.ResponseSource, Is.EqualTo("Acquirer"));
        }
    }

    [TestCase("Refund", PaymentEventType.Refunded)]
    [TestCase("Reversal", PaymentEventType.Reversed)]
    [Req("Req", "ACME-16")]
    public void Map_AppliedAdjustment_IsAReversalOrRefund(string type, PaymentEventType expected)
    {
        var mapped = Map(InboxSource.TransactionStatus, With(Status(), "transactionType", type));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapped.OrderNumber, Is.EqualTo("ZP0000000001"));
            Assert.That(mapped.TransactionId, Is.Null);
            Assert.That(mapped.Event.EventType, Is.EqualTo(expected));
            Assert.That(mapped.Event.Source, Is.EqualTo(PaymentEventSource.TransactionStatus));
            Assert.That(mapped.Event.SourceEventKey, Is.EqualTo("status:key"));
            Assert.That(mapped.Event.Amount, Is.EqualTo(500));
        }
    }

    [TestCase("Refund", false, "00", PaymentEventType.RefundNotApplied)]
    [TestCase("Refund", true, "05", PaymentEventType.RefundNotApplied)]
    [TestCase("Reversal", null, "00", PaymentEventType.ReversalNotApplied)]
    [Req("Req", "ACME-16")]
    public void Map_UnappliedAdjustment_IsRecordedAsNotApplied(
        string type, bool? approved, string code, PaymentEventType expected)
    {
        var payload = With(With(With(Status(), "transactionType", type), "isApproved", approved), "txResultCode", code);

        var mapped = Map(InboxSource.TransactionStatus, payload);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapped.Event.EventType, Is.EqualTo(expected));
            Assert.That(mapped.Event.Amount, Is.EqualTo(500));
        }
    }

    [Test, Req("Req", "ACME-16")]
    public void Map_UnexpectedTransactionType_IsAnAnomaly() =>
        Assert.That(
            Map(InboxSource.TransactionStatus, With(Status(), "transactionType", "Chargeback")).Event.Reason,
            Is.EqualTo("unexpected-transaction-type"));

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(null)]
    [Req("Req", "ACME-16")]
    public void Map_AdjustmentWithoutAPositiveAmount_IsAnAnomaly(int? amount)
    {
        var mapped = Map(InboxSource.TransactionStatus, With(Status(), "transactionAmount", amount));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapped.Event.EventType, Is.EqualTo(PaymentEventType.Anomaly));
            Assert.That(mapped.Event.Reason, Is.EqualTo("invalid-adjustment-amount"));
        }
    }

    [Test, Req("Req", "REQ-28")]
    public void Map_NoTransactionTime_UsesTheReceiveTime() =>
        Assert.That(
            Map(InboxSource.TransactionStatus, With(Status(), "transactionDateTime", null)).Event.OccurredAt,
            Is.EqualTo(Received));

    [Test, Req("Req", "ACME-05")]
    public void Map_OversizedValues_AreTruncatedToTheirColumns()
    {
        var payload = Advice();
        foreach (var field in new[] { "ResponseSource", "AuthCode", "ReconID" })
        {
            payload[field] = new string('x', 200);
        }

        var approved = Map(InboxSource.PaymentAdvice, payload).Event;
        var declined = Map(InboxSource.PaymentAdvice, With(Advice(), "ResponseCode", "99999")).Event;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(approved.ResponseSource, Has.Length.EqualTo(50));
            Assert.That(approved.AuthCode, Has.Length.EqualTo(6));
            Assert.That(approved.ReconId, Has.Length.EqualTo(50));
            Assert.That(declined.ResponseCode, Has.Length.EqualTo(3));
        }
    }

    [TestCase("""{"TransactionID":"t-1","Amount":"lots"}""")]
    [TestCase("""{"TransactionID":"t-1","Amount":19.99}""")]
    [TestCase("null")]
    [Req("Req", "ACME-14")]
    public void Map_FieldsOfTheWrongType_IsNull(string payload) =>
        Assert.That(AcmeNotificationHelper.Map(InboxSource.PaymentAdvice, "key", payload, Received), Is.Null);
}
