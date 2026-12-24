using System.Net;
using System.Text;
using Testcontainers.PostgreSql;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.IntegrationTests.Stub;

namespace Zapper.Payments.IntegrationTests.Webhooks;

/// <summary>Spec 03: receiving, authenticating and storing notifications.</summary>
[TestFixture]
public sealed class WebhookEndpointTests
{
    // The worked example from the brief's appendix.
    private const string Signature = "KURAJlPrV3BWvWzsGBgr0EzClUSfu3itG62dM5Lqy/Y=";
    private const string Example =
        """{"transactionUUID":"7f3a9c12-4b8e-4d21-9f0a-6c5e2d81b4a7","transactionType":"Reversal","transactionDateTime":"2026-03-04T08:02:11.417","rrn":"MR43851259","transactionAmount":1999,"currencyCode":"ZAR","txResultCode":"00","isApproved":true}""";

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private WebhookHost host = null!;

    [OneTimeSetUp]
    public Task StartDatabaseAsync() => postgres.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabaseAsync() => await postgres.DisposeAsync();

    [SetUp]
    public async Task StartAsync() => host = await WebhookHost.StartAsync(postgres.GetConnectionString());

    [TearDown]
    public async Task StopAsync() => await host.DisposeAsync();

    [Test, Property("Req", "ACME-14"), Property("Req", "DEC-03")]
    public async Task Advice_WithCredentials_IsStoredBeforeTheAnswer()
    {
        using var response = await host.PostAdviceAsync(WebhookHost.Advice("t-1"));

        var rows = await host.InboxAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Status, Is.EqualTo(InboxStatus.Pending));
            Assert.That(rows[0].Source, Is.EqualTo(InboxSource.PaymentAdvice));
        }
    }

    [TestCase(null, AcmeStubHost.AdviceUsername)]
    [TestCase("wrong", AcmeStubHost.AdviceUsername)]
    [TestCase(WebhookHost.CurrentPassword, "someone-else")]
    [Property("Req", "ACME-14")]
    public async Task Advice_WithoutValidCredentials_IsRefusedAndNotStored(string? password, string username)
    {
        var body = Encoding.UTF8.GetBytes(WebhookHost.Advice("t-1").ToJsonString());

        using var response = await host.PostAdviceAsync(body, password, username);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(await host.InboxAsync(), Is.Empty);
        }
    }

    [Test, Property("Req", "ACME-15")]
    public async Task Status_WorkedExample_VerifiesButNotWithOneByteChanged()
    {
        var body = Encoding.UTF8.GetBytes(Example);
        var changed = Encoding.UTF8.GetBytes(Example.Replace("1999", "1998", StringComparison.Ordinal));

        using var refused = await host.PostStatusAsync(changed, Signature);
        var afterRefusal = await host.InboxAsync();
        using var accepted = await host.PostStatusAsync(body, Signature);

        var rows = await host.InboxAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(afterRefusal, Is.Empty);
            Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(rows.Single().RawBody, Is.EqualTo(Example));
            Assert.That(rows.Single().DedupeKey, Is.EqualTo("7f3a9c12-4b8e-4d21-9f0a-6c5e2d81b4a7"));
        }
    }

    [Test, Property("Req", "ACME-15")]
    public async Task Status_WithoutASignature_IsRefused()
    {
        using var response = await host.PostStatusAsync(Encoding.UTF8.GetBytes(Example), signature: null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test, Property("Req", "DEC-07")]
    public async Task BothEndpoints_WithThePreviousCredentials_Accept()
    {
        var advice = Encoding.UTF8.GetBytes(WebhookHost.Advice("t-1").ToJsonString());
        var status = Encoding.UTF8.GetBytes(Example);

        using var first = await host.PostAdviceAsync(advice, AcmeStubHost.AdvicePassword);
        using var second = await host.PostStatusAsync(status, WebhookHost.Sign(status, AcmeStubHost.WebhookSecret));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [TestCase("not json")]
    [TestCase("""{"Amount":5}""")]
    [Property("Req", "ACME-14")]
    public async Task Advice_Malformed_IsParkedAndAcknowledged(string body)
    {
        using var response = await host.PostAdviceAsync(Encoding.UTF8.GetBytes(body));
        using var again = await host.PostAdviceAsync(Encoding.UTF8.GetBytes(body));

        var row = (await host.InboxAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Parked));
            Assert.That(row.ParkedReason, Is.EqualTo("unparseable"));
            Assert.That(row.DedupeKey, Does.StartWith("unparseable:"));
            Assert.That(row.RawBody, Is.EqualTo(body));
        }
    }

    [TestCase(new byte[] { 0xC3, 0x28 })]
    [TestCase(new byte[] { 0x7B, 0x00, 0x7D })]
    [Property("Req", "ACME-14")]
    public async Task Advice_UnreadableBytes_AreParkedAsBase64(byte[] body)
    {
        using var response = await host.PostAdviceAsync(body);

        var row = (await host.InboxAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Parked));
            Assert.That(row.ParkedReason, Is.EqualTo("unreadable-body"));
            Assert.That(row.BodyEncoding, Is.EqualTo("base64"));
            Assert.That(row.DedupeKey, Does.StartWith("unreadable:"));
            Assert.That(Convert.FromBase64String(row.RawBody), Is.EqualTo(body));
        }
    }

    [Test, Property("Req", "REQ-20")]
    public async Task Advice_DeliveredThreeTimes_IsStoredOnceAndAppliedOnce()
    {
        var id = await host.Worker.SubmitAsync();
        var payment = await host.Worker.PaymentAsync(id);
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            using var response = await host.PostAdviceAsync(WebhookHost.Advice(payment));
            statuses.Add(response.StatusCode);
        }

        await host.ProcessAsync();

        var events = await host.EventsAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(statuses, Is.All.EqualTo(HttpStatusCode.OK));
            Assert.That(await host.InboxAsync(), Has.Count.EqualTo(1));
            Assert.That(events.Count(e => e.Source == PaymentEventSource.PaymentAdvice), Is.EqualTo(1));
        }
    }

    [Test, Property("Req", "REQ-20"), Property("Req", "ACME-18")]
    public async Task Stub_DuplicateAdvice_IsStoredOnceAndAppliedOnce()
    {
        var payment = await host.SendAsync(token: "tok_duplicate_advice");
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while ((int)(await host.Stub.RecordAsync(payment.TransactionId))["adviceDeliveries"]! < 3)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
        }

        await host.WaitForInboxAsync(1);
        await host.ProcessAsync();

        var events = await host.EventsAsync(payment.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await host.InboxAsync(), Has.Count.EqualTo(1));
            Assert.That(events.Count(e => e.Source == PaymentEventSource.PaymentAdvice), Is.EqualTo(1));
        }
    }

    [Test, Property("Req", "ACME-14")]
    public async Task Advice_OverTheBodyLimit_IsRefused()
    {
        using var response = await host.PostAdviceAsync(new byte[(64 * 1024) + 1]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
            Assert.That(await host.InboxAsync(), Is.Empty);
        }
    }

    [Test, Property("Req", "DEC-03")]
    public async Task Advice_DatabaseUnavailable_AsksAcmeToSendAgain()
    {
        // Nothing listens on port 1.
        await using var api = WebhookHost.Api("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2");
        using var client = api.CreateClient();
        // Acme must get an answer rather than wait out database retries.
        client.Timeout = TimeSpan.FromSeconds(10);
        using var request = new HttpRequestMessage(HttpMethod.Post, WebhookHost.AdvicePath)
        {
            Content = new StringContent(WebhookHost.Advice("t-1").ToJsonString()),
        };
        request.Headers.Authorization = new("Basic", Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{AcmeStubHost.AdviceUsername}:{WebhookHost.CurrentPassword}")));

        using var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }
}
