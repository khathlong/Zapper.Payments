using System.Text;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure.Helpers.Acme;
using ReqAttribute = NUnit.Framework.PropertyAttribute;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class AcmeNotificationKeyHelperTests
{
    private static string? Read(InboxSource source, string body) =>
        AcmeNotificationKeyHelper.Read(source, Encoding.UTF8.GetBytes(body));

    [Test, Req("Req", "REQ-20")]
    public void Read_Advice_JoinsTheFourFields() =>
        Assert.That(
            Read(
                InboxSource.PaymentAdvice,
                """{"TransactionID":"t-1","RequestType":"Payment","ResponseCode":"00","SystemsTraceAuditNumber":"42","x":1}"""),
            Is.EqualTo("t-1|Payment|00|42"));

    [Test, Req("Req", "ACME-14")]
    public void Read_AdviceWithOnlyATransactionId_LeavesTheOtherSegmentsEmpty() =>
        Assert.That(Read(InboxSource.PaymentAdvice, """{"TransactionID":"t-1"}"""), Is.EqualTo("t-1|||"));

    [Test, Req("Req", "REQ-20")]
    public void Read_TransactionStatus_IsTheUuid() =>
        Assert.That(
            Read(InboxSource.TransactionStatus, """{"transactionUUID":"u-1","rrn":"ZP0000000001"}"""),
            Is.EqualTo("u-1"));

    [Test, Req("Req", "ACME-14")]
    public void Read_ByteOrderMark_IsSkipped()
    {
        byte[] body = [0xEF, 0xBB, 0xBF, .. """{"transactionUUID":"u-1"}"""u8];

        Assert.That(AcmeNotificationKeyHelper.Read(InboxSource.TransactionStatus, body), Is.EqualTo("u-1"));
    }

    [TestCase("not json")]
    [TestCase("[1]")]
    [TestCase("{}")]
    [TestCase("""{"TransactionID":""}""")]
    [TestCase("""{"TransactionID":7}""")]
    [TestCase("""{"transactionID":"wrong-casing"}""")]
    [TestCase("""{"TransactionID":"\ud800"}""")]
    [Req("Req", "ACME-14")]
    public void Read_UnreadableBodyOrNoRequiredField_IsNull(string body) =>
        Assert.That(Read(InboxSource.PaymentAdvice, body), Is.Null);

    [TestCase(151)]
    [TestCase(1000)]
    [Req("Req", "REQ-20")]
    public void Read_KeyTooLongForTheColumn_IsHashed(int length) =>
        Assert.That(
            Read(InboxSource.TransactionStatus, $$"""{"transactionUUID":"{{new string('a', length)}}"}"""),
            Does.StartWith("h:").And.Length.EqualTo(66));

    [Test, Req("Req", "REQ-20")]
    public void Read_KeyWithANulCharacter_IsHashed() =>
        Assert.That(
            Read(InboxSource.TransactionStatus, """{"transactionUUID":"a\u0000b"}"""),
            Does.StartWith("h:"));
}
