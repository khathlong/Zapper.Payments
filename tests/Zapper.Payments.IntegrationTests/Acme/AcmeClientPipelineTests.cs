using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;
using Zapper.Payments.Domain.Outcomes;

namespace Zapper.Payments.IntegrationTests.Acme;

/// <summary>Spec 02: the pipeline against a fake network.</summary>
[TestFixture]
public sealed class AcmeClientPipelineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 11, 56, 36, 533, TimeSpan.Zero);

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private static readonly string[] EnvelopeFields = ["MessageHeader", "PaymentRequest"];

    private FakeTimeProvider time = null!;
    private FakeAcmeHandler handler = null!;
    private AcmeClientHost host = null!;

    [OneTimeSetUp]
    public async Task StartDatabaseAsync()
    {
        await postgres.StartAsync();
        using var migrator = new AcmeClientHost(postgres.GetConnectionString());
        await migrator.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task StopDatabaseAsync() => await postgres.DisposeAsync();

    [SetUp]
    public void Start()
    {
        time = new FakeTimeProvider(Now);
        handler = new FakeAcmeHandler();
        host = new AcmeClientHost(postgres.GetConnectionString(), handler, time);
    }

    [TearDown]
    public void Stop()
    {
        host.Dispose();
        handler.Dispose();
    }

    [Test, Property("Req", "ACME-01"), Property("Req", "ACME-02"), Property("Req", "ACME-03"), Property("Req", "ACME-09")]
    public async Task Submit_Request_MatchesTheWireFormat()
    {
        var payment = NewPayment();

        await host.SubmitAsync(payment);

        var sent = handler.Sent.Single();
        var body = JsonNode.Parse(sent.Body!)!.AsObject();
        var header = body["MessageHeader"]!.AsObject();
        var request = body["PaymentRequest"]!.AsObject();
        var expected = new JsonObject
        {
            ["MerchantID"] = AcmeClientHost.MerchantId,
            ["TransactionID"] = payment.TransactionId,
            ["OrderNumber"] = payment.OrderNumber,
            ["Amount"] = 1999,
            ["CurrencyCode"] = "ZAR",
            ["PaymentService"] = "CardNotPresent",
            ["Card"] = new JsonObject { ["Token"] = "tok_approve" },
            ["CardOnFileScenario"] = "CIT",
            ["SubMerchantID"] = "ZAP0004182",
            ["MerchantCategoryCode"] = "5812",
            ["CardAcceptorName"] = "ZAP*CAFE DEL SOL       CAPE TOWN    WCZA",
            ["Email"] = "approve@example.com",
        };
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sent.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(sent.Url.AbsolutePath, Is.EqualTo("/api/payment"));
            Assert.That(sent.Authorization, Is.EqualTo("Bearer " + AcmeClientHost.ApiKey));
            Assert.That(body.Select(x => x.Key), Is.EqualTo(EnvelopeFields));
            Assert.That(header["Channel"]!.ToString(), Is.EqualTo("App"));
            Assert.That(header["MessageDateTime"]!.ToString(), Is.EqualTo("2026-12-21T13:56:36.533"));
            Assert.That(Guid.TryParse(header["MessageID"]!.ToString(), out _), Is.True);
            Assert.That(JsonNode.DeepEquals(request, expected), Is.True, request.ToJsonString());
        }
    }

    [Test, Property("Req", "ACME-13")]
    public async Task Query_Request_GetsByTransactionId()
    {
        var payment = NewPayment();

        await host.QueryAsync(payment);

        var sent = handler.Sent.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sent.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(sent.Url.PathAndQuery, Is.EqualTo(
                $"/apirttq/query/Merchant/{AcmeClientHost.MerchantId}?TransactionID={payment.TransactionId}"));
            Assert.That(sent.Body, Is.Null);
        }
    }

    [Test, Property("Req", "ACME-10")]
    public async Task Submit_429WithShortRetryAfter_RetriesOnceWithTheIdenticalBody()
    {
        handler.Respond = Script(
            () => FakeAcmeHandler.Reply(HttpStatusCode.TooManyRequests, "E29", "Failure", retryAfterSeconds: 1),
            () => FakeAcmeHandler.Reply(HttpStatusCode.OK, "00"));

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.TypeOf<Approved>());
            Assert.That(handler.Sent, Has.Count.EqualTo(2));
            Assert.That(handler.Sent.Select(x => x.Body).Distinct().Count(), Is.EqualTo(1));
        }
    }

    [Test, Property("Req", "ACME-10")]
    public async Task Submit_429WithLongRetryAfter_IsNotSentWithoutARetry()
    {
        handler.Respond = Script(
            () => FakeAcmeHandler.Reply(HttpStatusCode.TooManyRequests, "E29", "Failure", retryAfterSeconds: 30));

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.EqualTo(new NotSent(TimeSpan.FromSeconds(30))));
            Assert.That(handler.Sent, Has.Count.EqualTo(1));
        }
    }

    [Test, Property("Req", "REQ-24"), Property("Req", "ACME-12")]
    public async Task Submit_HangsBeyondTheAttemptTimeout_IsUnknownAndNotRetried()
    {
        handler.Respond = async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return FakeAcmeHandler.Reply(HttpStatusCode.OK, "00");
        };

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.EqualTo(new Unknown("timeout")));
            Assert.That(handler.Sent, Has.Count.EqualTo(1));
        }
    }

    [TestCase(503, "E50", typeof(Unknown), 3)]
    [TestCase(401, "E02", typeof(Misconfigured), 1)]
    [TestCase(400, "E01", typeof(Rejected), 1)]
    [Property("Req", "ACME-10")]
    public async Task Submit_ErrorStatus_MapsToItsOutcome(int status, string code, Type expected, int attempts)
    {
        handler.Respond = (_, _) => Task.FromResult(FakeAcmeHandler.Reply((HttpStatusCode)status, code, "Failure"));

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.TypeOf(expected));
            Assert.That(handler.Sent, Has.Count.EqualTo(attempts));
        }
    }

    [Test, Property("Req", "ACME-08"), Property("Req", "ACME-10")]
    public async Task Submit_409E09_IsReferenceInUseWithTheHoldingId()
    {
        handler.Respond = Script(
            () => FakeAcmeHandler.Reply(HttpStatusCode.Conflict, "E09", "Failure", transactionId: "holder-1"));

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        Assert.That(outcome.Value, Is.EqualTo(new ReferenceInUse("holder-1")));
    }
    [Test, Property("Req", "REQ-06")]
    public async Task Submit_CircuitOpen_IsNotSentWithoutReachingTheNetwork()
    {
        handler.Respond = (_, _) => Task.FromResult(
            FakeAcmeHandler.Reply(HttpStatusCode.ServiceUnavailable, "E50", "Failure"));
        for (var call = 0; call < 7; call++)
        {
            await RunAsync(host.SubmitAsync(NewPayment()));
        }

        var sentBefore = handler.Sent.Count;

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.EqualTo(new NotSent(TimeSpan.FromSeconds(1))));
            Assert.That(handler.Sent, Has.Count.EqualTo(sentBefore));
        }
    }


    [Test, Property("Req", "REQ-06"), Property("Req", "DEC-09")]
    public async Task Submit_HundredAtOnce_StaysWithinTheRateLimit()
    {
        // The limiter runs on real timers, so this one test uses the real clock.
        var network = new FakeAcmeHandler
        {
            Respond = async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), token);
                return FakeAcmeHandler.Reply(HttpStatusCode.OK, "00");
            },
        };
        using var real = new AcmeClientHost(postgres.GetConnectionString(), network);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => real.SubmitAsync(AcmeClientHost.NewPayment())));

        var starts = network.Sent.Select(x => x.Timestamp).Order().ToList();
        var busiest = starts.Max(from => starts.Count(
            x => x >= from && TimeProvider.System.GetElapsedTime(from, x) < TimeSpan.FromSeconds(1)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(busiest, Is.LessThanOrEqualTo(21));
            Assert.That(outcomes.Count(x => x.Value is Approved), Is.EqualTo(starts.Count));
            Assert.That(outcomes.Count(x => x.Value is NotSent), Is.EqualTo(100 - starts.Count).And.GreaterThan(0));
        }
    }

    [Test, Property("Req", "REQ-29")]
    public async Task Submit_AnyCall_WritesOneRedactedAuditRow()
    {
        var payment = NewPayment();

        await host.SubmitAsync(payment, "tok_secret_value_9876");

        var row = (await host.AuditAsync(payment.Id)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.HttpStatus, Is.EqualTo(200));
            Assert.That(row.AcmeMessageId, Is.EqualTo("acme-message-1"));
            Assert.That(row.OurMessageId, Is.Not.Null.And.Not.Empty);
            Assert.That(row.RequestBody, Does.Contain("****9876").And.Contain("a***@example.com"));
            Assert.That(row.RequestBody, Does.Not.Contain("tok_secret").And.Not.Contain("approve@example.com"));
            Assert.That(row.ResponseBody, Does.Contain("MR1"));
        }
    }

    [Test, Property("Req", "REQ-29")]
    public async Task Query_Audit_HasNoRequestBodyAndStoresHtmlAsAJsonString()
    {
        handler.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent("<html>" + new string('x', 10_000) + "</html>"),
        });
        var payment = NewPayment();

        await RunAsync(host.QueryAsync(payment));

        var row = (await host.AuditAsync(payment.Id)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.RequestBody, Is.Null);
            Assert.That(row.HttpStatus, Is.EqualTo(502));
            Assert.That(JsonNode.Parse(row.ResponseBody!)!.GetValue<string>(), Does.StartWith("<html>"));
            Assert.That(row.ResponseBody, Has.Length.LessThan(4200));
        }
    }

    [Test, Property("Req", "REQ-29")]
    public async Task Submit_AuditFails_LeavesTheOutcomeUnchanged()
    {
        using var broken = new AcmeClientHost(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1", new FakeAcmeHandler());

        var outcome = await broken.SubmitAsync(AcmeClientHost.NewPayment());

        Assert.That(outcome.Value, Is.TypeOf<Approved>());
    }

    [Test, Property("Req", "ACME-11")]
    public void Client_PooledConnections_AreDroppedBeforeAcmeClosesThem()
    {
        using var configured = new AcmeClientHost(postgres.GetConnectionString());
        var options = configured.Services
            .GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>()
            .Get("IAcmeClientService");
        var builder = new CapturingHandlerBuilder(configured.Services);
        foreach (var action in options.HttpMessageHandlerBuilderActions)
        {
            action(builder);
        }

        Assert.That(
            ((SocketsHttpHandler)builder.PrimaryHandler).PooledConnectionIdleTimeout,
            Is.LessThan(TimeSpan.FromSeconds(60)));
    }

    [Test, Property("Req", "REQ-24"), Property("Req", "DEC-18")]
    public async Task Submit_NothingListening_IsNotSentWithNoHttpStatusAudited()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var unreachable = new AcmeClientHost(
            postgres.GetConnectionString(), baseUrl: new Uri($"http://127.0.0.1:{port}"));
        var payment = AcmeClientHost.NewPayment();

        var outcome = await unreachable.SubmitAsync(payment);

        var rows = await unreachable.AuditAsync(payment.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.EqualTo(new NotSent(TimeSpan.FromSeconds(1))));
            Assert.That(rows.Single().HttpStatus, Is.Null);
            Assert.That(rows.Single().Error, Is.Not.Null);
        }
    }

    [Test, Property("Req", "DEC-18")]
    public async Task Submit_503ThenLong429_IsUnknown()
    {
        handler.Respond = Script(
            () => FakeAcmeHandler.Reply(HttpStatusCode.ServiceUnavailable, "E50", "Failure"),
            () => FakeAcmeHandler.Reply(HttpStatusCode.TooManyRequests, "E29", "Failure", retryAfterSeconds: 30));

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        Assert.That(outcome.Value, Is.EqualTo(new Unknown("possible-earlier-attempt")));
    }

    [Test, Property("Req", "DEC-18")]
    public async Task Submit_503Then401_IsUnknown()
    {
        handler.Respond = Script(
            () => FakeAcmeHandler.Reply(HttpStatusCode.ServiceUnavailable, "E50", "Failure"),
            () => FakeAcmeHandler.Reply(HttpStatusCode.Unauthorized, "E02", "Failure"));

        var outcome = await RunAsync(host.SubmitAsync(NewPayment()));

        Assert.That(outcome.Value, Is.EqualTo(new Unknown("possible-earlier-attempt")));
    }

    [Test, Property("Req", "DEC-04")]
    public async Task Submit_ExpiresWhileWaitingToRetry_MakesNoFurtherAttempt()
    {
        handler.Respond = Script(
            () => FakeAcmeHandler.Reply(HttpStatusCode.TooManyRequests, "E29", "Failure", retryAfterSeconds: 2),
            () => FakeAcmeHandler.Reply(HttpStatusCode.OK, "00"));
        var payment = NewPayment();
        payment.ExpiresAt = time.GetUtcNow().AddSeconds(1);

        var outcome = await RunAsync(host.SubmitAsync(payment));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.EqualTo(new Unknown("expired-during-retry")));
            Assert.That(handler.Sent, Has.Count.EqualTo(1));
        }
    }

    [Test, Property("Req", "DEC-04")]
    public async Task Submit_AlreadyExpired_SendsNothing()
    {
        var payment = NewPayment();
        payment.ExpiresAt = time.GetUtcNow().AddSeconds(-1);

        var outcome = await host.SubmitAsync(payment);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Value, Is.EqualTo(new NotSent(TimeSpan.Zero)));
            Assert.That(handler.Sent, Is.Empty);
        }
    }

    private Domain.Entities.Payment NewPayment() =>
        AcmeClientHost.NewPayment(expiresAt: time.GetUtcNow().AddMinutes(30));

    private static Func<int, CancellationToken, Task<HttpResponseMessage>> Script(
        params Func<HttpResponseMessage>[] replies) =>
        (attempt, _) => Task.FromResult(replies[Math.Min(attempt, replies.Length) - 1]());

    /// <summary>Moves the fake clock on until the call's retry delays and timeouts have elapsed.</summary>
    private async Task<T> RunAsync<T>(Task<T> call)
    {
        while (!call.IsCompleted)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20));
            time.Advance(TimeSpan.FromMilliseconds(500));
        }

        return await call;
    }
}
