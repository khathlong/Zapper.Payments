using System.Security.Cryptography;
using System.Text;
using Zapper.Payments.Domain.Helpers.Payments;

namespace Zapper.Payments.UnitTests.Domain;

[TestFixture]
public sealed class EventKeyHelperTests
{
    private static readonly string[] Expected =
    [
        "created", "submitted:2", "sync:2", "rttq:00", "advice:t|SALE|00|1", "status:uuid", "unknown:timeout:2",
        "expired", "failed:rejected", "anomaly:currency-mismatch:payment", "anomaly:currency-mismatch:status:uuid",
    ];

    [Test, Property("Req", "REQ-20")]
    public void Builders_EveryEvent_UseTheSpecifiedFormat()
    {
        string[] keys =
        [
            EventKeyHelper.Created(), EventKeyHelper.Submitted(2), EventKeyHelper.SyncResponse(2), EventKeyHelper.Reconciler("00"),
            EventKeyHelper.PaymentAdvice("t|SALE|00|1"), EventKeyHelper.TransactionStatus("uuid"), EventKeyHelper.Unknown("timeout", 2),
            EventKeyHelper.Expired(), EventKeyHelper.Failed("rejected"), EventKeyHelper.Anomaly("currency-mismatch"),
            EventKeyHelper.Anomaly("currency-mismatch", "status:uuid"),
        ];

        Assert.That(keys, Is.EqualTo(Expected));
    }

    [Test, Property("Req", "REQ-20")]
    public void Builders_KeyOver100Characters_IsHashed()
    {
        var dedupeKey = new string('a', 200);
        var expected = "h:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("advice:" + dedupeKey)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(EventKeyHelper.PaymentAdvice(dedupeKey), Is.EqualTo(expected));
            Assert.That(EventKeyHelper.PaymentAdvice(new string('a', 93)), Has.Length.EqualTo(100).And.StartsWith("advice:"));
        }
    }
}
