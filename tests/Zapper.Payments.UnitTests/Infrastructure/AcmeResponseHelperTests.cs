using System.Net;
using System.Text.Json;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using Zapper.Payments.Infrastructure.Models.Acme.Contracts;

namespace Zapper.Payments.UnitTests.Infrastructure;

/// <summary>Spec 02 §7, row by row.</summary>
[TestFixture]
public sealed class AcmeResponseHelperTests
{
    private const AcmeOperation Submit = AcmeOperation.SubmitPayment;
    private const AcmeOperation Query = AcmeOperation.QueryTransaction;

    [Test, Property("Req", "ACME-06"), Property("Req", "ACME-17")]
    public void Map_ApprovedWithSmallerAuthAmount_KeepsIt()
    {
        var outcome = Map(Submit, 200, Body("00", "Success", authAmount: 1000));

        var approved = (Approved)outcome.Value!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(approved.AuthorisedAmount, Is.EqualTo(1000));
            Assert.That(approved.AuthCode, Is.EqualTo("123456"));
            Assert.That(approved.ReconId, Is.EqualTo("MR1"));
            Assert.That(approved.AcmeTransactionAt, Is.EqualTo(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero)));
        }
    }

    [Test, Property("Req", "ACME-17")]
    public void Map_ApprovedWithoutAuthAmount_UsesTheRequestedAmount() =>
        Assert.That(((Approved)Map(Submit, 200, Body("00", "Success")).Value!).AuthorisedAmount, Is.EqualTo(1999));

    [TestCase("Success")]
    [TestCase("Failure")]
    [TestCase("Complete")]
    [Property("Req", "ACME-06")]
    public void Map_OtherCodeWithFinalStatus_IsDeclined(string status) =>
        Assert.That(Map(Submit, 200, Body("51", status)).Value, Is.TypeOf<Declined>());

    [TestCase(200, "{}")]
    [TestCase(200, "<html></html>")]
    [TestCase(200, """{"PaymentResponse":{"TransactionStatus":"Success"}}""")]
    [TestCase(200, """{"PaymentResponse":{"TransactionStatus":"Success","ResponseDetail":{"Code":""}}}""")]
    [Property("Req", "ACME-06")]
    public void Map_UnreadableSuccess_IsUnknown(int status, string body) =>
        Assert.That(Map(Submit, status, body).Value, Is.EqualTo(new Unknown("unreadable-response")));

    [Test, Property("Req", "ACME-05"), Property("Req", "ACME-13")]
    public void Map_ProcessingQueryWithUnknownFields_IsPending()
    {
        var body = """{"Extra":1,"PaymentResponse":{"TransactionStatus":"Processing","New":{},"ResponseDetail":{"Code":"00"}}}""";

        Assert.That(Map(Query, 200, body).Value, Is.TypeOf<Pending>());
    }

    [Test, Property("Req", "ACME-06")]
    public void Map_ProcessingSubmit_IsUnknown() =>
        Assert.That(Map(Submit, 200, Body("00", "Processing")).Value, Is.EqualTo(new Unknown("processing")));

    [Test, Property("Req", "ACME-06")]
    public void Map_UnrecognisedStatus_IsUnknownNotDeclined() =>
        Assert.That(Map(Submit, 200, Body("51", "Other")).Value, Is.EqualTo(new Unknown("unrecognised-status")));

    [Test, Property("Req", "ACME-13")]
    public void Map_404_IsNotFoundOnlyForAQuery()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Map(Query, 404, "").Value, Is.TypeOf<NotFound>());
            Assert.That(Map(Submit, 404, "").Value, Is.EqualTo(new Unknown("http-404")));
        }
    }

    [Test, Property("Req", "ACME-08")]
    public void Map_409_IsReferenceInUseOnlyForASubmitWithE09()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Map(Submit, 409, Body("E09", "Failure", "holder")).Value, Is.EqualTo(new ReferenceInUse("holder")));
            Assert.That(Map(Submit, 409, Body("E01", "Failure", "holder")).Value, Is.EqualTo(new Unknown("http-409")));
            Assert.That(Map(Submit, 409, Body("E09", "Failure")).Value, Is.EqualTo(new Unknown("http-409")));
            Assert.That(Map(Query, 409, Body("E09", "Failure", "holder")).Value, Is.EqualTo(new Unknown("http-409")));
        }
    }

    [TestCase(401)]
    [TestCase(403)]
    [Property("Req", "ACME-10")]
    public void Map_Unauthorised_IsMisconfigured(int status) =>
        Assert.That(Map(Submit, status, Body("E02", "Failure")).Value, Is.EqualTo(new Misconfigured("E02")));

    [Test, Property("Req", "ACME-10")]
    public void Map_400_IsRejected() =>
        Assert.That(Map(Submit, 400, Body("E01", "Failure")).Value, Is.EqualTo(new Rejected("E01", "d")));

    [Test, Property("Req", "ACME-10")]
    public void Map_429_IsNotSentAfterRetryAfter() =>
        Assert.That(
            AcmeResponseHelper.Map(Submit, HttpStatusCode.TooManyRequests, "", TimeSpan.FromSeconds(30), 1999).Value,
            Is.EqualTo(new NotSent(TimeSpan.FromSeconds(30))));

    [TestCase(408)]
    [TestCase(418)]
    [TestCase(500)]
    [TestCase(504)]
    [Property("Req", "ACME-10")]
    public void Map_AnyOtherStatus_IsUnknown(int status) =>
        Assert.That(Map(Submit, status, "").Value, Is.EqualTo(new Unknown($"http-{status}")));

    [Test, Property("Req", "DEC-18")]
    public void AfterPossibleSend_NotSentMisconfiguredOrRejected_BecomesUnknown()
    {
        var expected = new Unknown("possible-earlier-attempt");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AcmeResponseHelper.AfterPossibleSend(new NotSent(null)).Value, Is.EqualTo(expected));
            Assert.That(AcmeResponseHelper.AfterPossibleSend(new Misconfigured("E02")).Value, Is.EqualTo(expected));
            Assert.That(AcmeResponseHelper.AfterPossibleSend(new Rejected("E01", null)).Value, Is.EqualTo(expected));
            Assert.That(AcmeResponseHelper.AfterPossibleSend(new NotFound()).Value, Is.TypeOf<NotFound>());
        }
    }

    private static GatewayOutcome Map(AcmeOperation operation, int status, string body) =>
        AcmeResponseHelper.Map(operation, (HttpStatusCode)status, body, retryAfter: null, requestedAmount: 1999);

    private static string Body(string code, string status, string? transactionId = null, long? authAmount = null) =>
        JsonSerializer.Serialize(
            new AcmePaymentResponse(
                null,
                new PaymentResponse(
                    transactionId, "2026-12-21T12:00:00.000", null, "MR1", null, "123456", status,
                    new ResponseDetail("Acquirer", code, "d", "m"), authAmount)),
            AcmeJsonHelper.PascalCase);
}
