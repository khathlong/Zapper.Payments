using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Testcontainers.PostgreSql;
using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.IntegrationTests.Acme;

namespace Zapper.Payments.IntegrationTests.Dispatch;

/// <summary>Spec 04 §4.3 and §5, with the client's answers chosen by the test.</summary>
[TestFixture]
public sealed class DispatchDecisionTests
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private Mock<IAcmeClientService> acme = null!;
    private DispatchHost host = null!;

    [OneTimeSetUp]
    public Task StartDatabaseAsync() => postgres.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabaseAsync() => await postgres.DisposeAsync();

    [SetUp]
    public async Task StartAsync()
    {
        acme = new Mock<IAcmeClientService>(MockBehavior.Strict);
        host = Mocked();
        await host.ResetAsync();
    }

    [TearDown]
    public void Stop() => host.Dispose();

    [Test, Property("Req", "DEC-04")]
    public async Task DispatchBatch_ExpiredAfterAPossibleSend_QueriesAndNeverResubmits()
    {
        SubmitThrows();
        QueryReturns(new Approved("00", null, null, null, 1999, null, null));
        var id = await host.SubmitAsync();
        await host.DispatchAsync();
        var failedAttempt = await host.OutboxAsync(id);
        await host.ExpireAsync(id);

        await host.DispatchAsync();
        var expired = await host.PaymentAsync(id);
        await host.AgeAsync(id, TimeSpan.FromSeconds(30));
        await host.ReconcileAsync();

        var keys = await host.EventKeysAsync(id);
        var resolved = await host.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(failedAttempt.LastError, Does.StartWith("InvalidOperationException"));
            Assert.That(failedAttempt.FirstSentAt, Is.Not.Null);
            Assert.That(expired.Status, Is.EqualTo(PaymentStatus.Unknown));
            Assert.That(keys, Does.Contain("unknown:expired-after-possible-send:1"));
            Assert.That(resolved.Status, Is.EqualTo(PaymentStatus.Approved));
        }

        acme.Verify(
            c => c.SubmitPaymentAsync(
                It.IsAny<Payment>(), It.IsAny<StoredCard>(), It.IsAny<SubMerchant>(), It.IsAny<CancellationToken>()),
            Times.Once());
    }

    [Test, Property("Req", "DEC-04")]
    public async Task DispatchBatch_ExpiredBeforeAnySend_FailsWithoutCallingAcme()
    {
        var id = await host.SubmitAsync();
        await host.ExpireAsync(id);

        await host.DispatchAsync();

        var payment = await host.PaymentAsync(id);
        var keys = await host.EventKeysAsync(id);
        var row = await host.OutboxAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Failed));
            Assert.That(keys, Does.Contain("expired"));
            Assert.That(row.ProcessedAt, Is.Not.Null);
        }
    }

    [Test, Property("Req", "REQ-06")]
    public async Task DispatchBatch_TwoInstances_SendEachRowOnce()
    {
        var sent = new ConcurrentQueue<Guid>();
        acme.Setup(c => c.SubmitPaymentAsync(
                It.IsAny<Payment>(), It.IsAny<StoredCard>(), It.IsAny<SubMerchant>(), It.IsAny<CancellationToken>()))
            .Returns(async (Payment payment, StoredCard _, SubMerchant _, CancellationToken ct) =>
            {
                sent.Enqueue(payment.Id);
                await Task.Delay(TimeSpan.FromMilliseconds(200), ct);
                return (GatewayOutcome)new Approved("00", null, null, null, 1999, null, null);
            });
        var ids = new List<Guid>();
        for (var i = 0; i < 30; i++)
        {
            ids.Add(await host.SubmitAsync());
        }

        using var second = Mocked();
        var results = await Task.WhenAll(host.DispatchAsync(), second.DispatchAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results.Sum(r => r.Claimed), Is.EqualTo(30));
            Assert.That(sent, Is.EquivalentTo(ids));
        }
    }

    [Test, Property("Req", "ACME-13")]
    public async Task Reconcile_NotFound_FailsOnlyAfterTheGracePeriod()
    {
        SubmitReturns(new Unknown("timeout"));
        QueryReturns(new NotFound());
        var id = await host.SubmitAsync();
        await host.DispatchAsync();
        await host.AgeAsync(id, TimeSpan.FromSeconds(90));
        await host.ReconcileAsync();
        var within = await host.PaymentAsync(id);
        await host.AgeAsync(id, TimeSpan.FromMinutes(3));

        await host.ReconcileAsync();

        var payment = await host.PaymentAsync(id);
        var keys = await host.EventKeysAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(within.Status, Is.EqualTo(PaymentStatus.Unknown));
            Assert.That(within.NextReconcileAt, Is.GreaterThan(TimeProvider.System.GetUtcNow()));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Failed));
            Assert.That(keys, Does.Contain("failed:not-received"));
        }
    }

    [Test, Property("Req", "ACME-13"), Property("Req", "DEC-15")]
    public async Task Reconcile_NotFoundForAnAdvisedApproval_KeepsQueryingAndAppendsNothing()
    {
        SubmitReturns(new Unknown("timeout"));
        QueryReturns(new NotFound());
        var id = await host.SubmitAsync();
        await host.DispatchAsync();
        await host.ApproveByAdviceAsync(id);
        await host.AgeAsync(id, TimeSpan.FromMinutes(10));

        await host.ReconcileAsync();

        var payment = await host.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(payment.RequiresAttention, Is.False);
            Assert.That(payment.ReconcileAttempts, Is.EqualTo(1));
        }
    }

    [Test, Property("Req", "ACME-13")]
    public async Task Reconcile_UnresolvedForADay_IsFlaggedOnceAndStillQueried()
    {
        SubmitReturns(new Unknown("timeout"));
        QueryReturns(new Pending());
        var id = await host.SubmitAsync();
        await host.DispatchAsync();
        await host.AgeAsync(id, TimeSpan.FromHours(25));
        await host.ReconcileAsync();
        await host.AgeAsync(id, TimeSpan.FromHours(26));

        await host.ReconcileAsync();

        var payment = await host.PaymentAsync(id);
        var keys = await host.EventKeysAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.AttentionReasons, Is.EqualTo("unresolved-24h"));
            Assert.That(payment.ReconcileAttempts, Is.EqualTo(2));
            Assert.That(
                payment.NextReconcileAt,
                Is.EqualTo(TimeProvider.System.GetUtcNow().AddHours(1)).Within(TimeSpan.FromMinutes(1)));
            Assert.That(keys.Count(k => k.StartsWith("anomaly:", StringComparison.Ordinal)), Is.EqualTo(1));
        }
    }

    [Test, Property("Req", "ACME-08")]
    public async Task DispatchBatch_AlreadyApprovedByAdvice_IsNotSent()
    {
        var id = await host.SubmitAsync();
        await host.ApproveByAdviceAsync(id);

        await host.DispatchAsync();

        var row = await host.OutboxAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.ProcessedAt, Is.Not.Null);
            Assert.That(row.Attempts, Is.Zero);
        }
    }

    [Test, Property("Req", "REQ-24")]
    public async Task Reconcile_StuckInSubmitted_IsResolved()
    {
        using var crash = new CancellationTokenSource();
        acme.Setup(c => c.SubmitPaymentAsync(
                It.IsAny<Payment>(), It.IsAny<StoredCard>(), It.IsAny<SubMerchant>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await crash.CancelAsync();
                throw new OperationCanceledException(crash.Token);
            });
        QueryReturns(new Approved("00", null, null, null, 1999, null, null));
        var id = await host.SubmitAsync();
        await host.DispatchAsync(crash.Token);
        var tooSoon = await host.ReconcileAsync();
        await host.AgeAsync(id, TimeSpan.FromMinutes(6));

        await host.ReconcileAsync();

        var payment = await host.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tooSoon.Claimed, Is.Zero);
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
        }
    }

    [Test, Property("Req", "ACME-08")]
    public async Task DispatchBatch_OurOwnReferenceInUse_IsUnknownThenQueried()
    {
        acme.Setup(c => c.SubmitPaymentAsync(
                It.IsAny<Payment>(), It.IsAny<StoredCard>(), It.IsAny<SubMerchant>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Payment payment, StoredCard _, SubMerchant _, CancellationToken _) =>
                new ReferenceInUse(payment.TransactionId));
        QueryReturns(new Approved("00", null, null, null, 1999, null, null));
        var id = await host.SubmitAsync();
        await host.DispatchAsync();
        var before = await host.PaymentAsync(id);
        await host.AgeAsync(id, TimeSpan.FromSeconds(30));

        await host.ReconcileAsync();

        var after = await host.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(before.Status, Is.EqualTo(PaymentStatus.Unknown));
            Assert.That(after.Status, Is.EqualTo(PaymentStatus.Approved));
        }
    }

    [Test, Property("Req", "DEC-04")]
    public async Task DispatchBatch_Misconfigured_ReleasesTheRowAsNeverSent()
    {
        SubmitReturns(new Misconfigured("E02"));
        var id = await host.SubmitAsync();
        var before = TimeProvider.System.GetUtcNow();

        await host.DispatchAsync();

        var row = await host.OutboxAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.ProcessedAt, Is.Null);
            Assert.That(row.FirstSentAt, Is.Null);
            Assert.That(row.AvailableAt, Is.GreaterThanOrEqualTo(before.AddSeconds(1)));
        }
    }

    [Test, Property("Req", "DEC-18")]
    public async Task DispatchBatch_ServerErrorThenRateLimit_IsUnknownNotFailed()
    {
        var handler = new FakeAcmeHandler
        {
            Respond = (attempt, _) => Task.FromResult(attempt == 1
                ? FakeAcmeHandler.Reply(HttpStatusCode.ServiceUnavailable, "E50")
                : FakeAcmeHandler.Reply(HttpStatusCode.TooManyRequests, "E29", retryAfterSeconds: 30)),
        };
        using var real = new DispatchHost(
            postgres.GetConnectionString(),
            configure: builder => builder.Services.AddHttpClient(nameof(IAcmeClientService))
                .ConfigurePrimaryHttpMessageHandler(() => handler));
        var id = await real.SubmitAsync();

        await real.DispatchAsync();
        await real.ExpireAsync(id);
        await real.DispatchAsync();

        var payment = await real.PaymentAsync(id);
        var row = await real.OutboxAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Unknown));
            Assert.That(row.ProcessedAt, Is.Not.Null);
        }
    }

    [Test, Property("Req", "DEC-04")]
    public async Task DispatchBatch_ThrowingBeforeEverySend_IsFailedOnTheTenthClaim()
    {
        var id = await host.SubmitAsync();
        // Makes recording the attempt fail, which is before anything is sent.
        await host.ExecuteAsync($"""
            CREATE OR REPLACE FUNCTION refuse_submitted() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN IF NEW.event_type = 'Submitted' THEN RAISE EXCEPTION 'refused'; END IF; RETURN NEW; END $$
            """);
        await host.ExecuteAsync(
            $"CREATE OR REPLACE TRIGGER refuse_submitted BEFORE INSERT ON payment_events FOR EACH ROW EXECUTE FUNCTION refuse_submitted()");

        try
        {
            for (var claim = 0; claim < 9; claim++)
            {
                await host.DispatchAsync();
                await host.MakeDueAsync(id);
            }

            var ninth = await host.PaymentAsync(id);
            await host.DispatchAsync();

            var row = await host.OutboxAsync(id);
            var payment = await host.PaymentAsync(id);
            var keys = await host.EventKeysAsync(id);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ninth.Status, Is.EqualTo(PaymentStatus.Pending));
                Assert.That(row.ClaimCount, Is.EqualTo(10));
                Assert.That(row.Attempts, Is.Zero);
                Assert.That(row.ProcessedAt, Is.Not.Null);
                Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Failed));
                Assert.That(keys, Does.Contain("failed:dispatch-attempts-exhausted"));
            }
        }
        finally
        {
            await host.ExecuteAsync($"DROP TRIGGER refuse_submitted ON payment_events");
        }
    }

    private DispatchHost Mocked() => new(
        postgres.GetConnectionString(),
        configure: builder => builder.Services.AddSingleton(acme.Object));

    private void SubmitReturns(GatewayOutcome outcome) =>
        acme.Setup(c => c.SubmitPaymentAsync(
                It.IsAny<Payment>(), It.IsAny<StoredCard>(), It.IsAny<SubMerchant>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);

    private void SubmitThrows() =>
        acme.Setup(c => c.SubmitPaymentAsync(
                It.IsAny<Payment>(), It.IsAny<StoredCard>(), It.IsAny<SubMerchant>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

    private void QueryReturns(GatewayOutcome outcome) =>
        acme.Setup(c => c.QueryTransactionAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome);
}
