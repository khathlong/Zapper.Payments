using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Testcontainers.PostgreSql;
using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure.Services.Acme;
using Zapper.Payments.IntegrationTests.Stub;

namespace Zapper.Payments.IntegrationTests.Dispatch;

/// <summary>Spec 04: the dispatcher and reconciler against the Acme stub.</summary>
[TestFixture]
public sealed class DispatchStubTests
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private AcmeStubHost stub = null!;
    private DispatchHost host = null!;

    [OneTimeSetUp]
    public Task StartDatabaseAsync() => postgres.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabaseAsync() => await postgres.DisposeAsync();

    [SetUp]
    public async Task StartAsync()
    {
        stub = await AcmeStubHost.StartAsync();
        host = new DispatchHost(postgres.GetConnectionString(), stub.Client.BaseAddress);
        await host.ResetAsync();
    }

    [TearDown]
    public async Task StopAsync()
    {
        host.Dispose();
        await stub.DisposeAsync();
    }

    [Test, Property("Req", "REQ-17"), Property("Req", "REQ-13")]
    public async Task DispatchBatch_ApproveToken_EndsApprovedWithTheAuthorisedAmount()
    {
        var id = await host.SubmitAsync();

        var result = await host.DispatchAsync();

        var payment = await host.PaymentAsync(id);
        var row = await host.OutboxAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Claimed, Is.EqualTo(1));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(payment.AuthorisedAmount, Is.EqualTo(1999));
            Assert.That(payment.LastSentAt, Is.Not.Null);
            Assert.That(row.ProcessedAt, Is.Not.Null);
            Assert.That(row.Attempts, Is.EqualTo(1));
            Assert.That(row.ClaimCount, Is.EqualTo(1));
        }
    }

    [Test, Property("Req", "REQ-18")]
    public async Task DispatchBatch_DeclineToken_EndsDeclinedWithTheMessage()
    {
        var id = await host.SubmitAsync(token: "tok_decline_51");

        await host.DispatchAsync();

        var payment = await host.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Declined));
            Assert.That(payment.ClientMessage, Is.EqualTo("There was not enough money in the account."));
            Assert.That(payment.Retryable, Is.False);
        }
    }

    [Test, Property("Req", "REQ-24"), Property("Req", "ACME-12")]
    public async Task Reconcile_TimedOutPayment_IsApprovedByQueryWithOneSubmission()
    {
        var id = await host.SubmitAsync(17777);
        await host.DispatchAsync();
        var timedOut = await host.PaymentAsync(id);
        await Task.Delay(AcmeStubHost.Hang);
        await host.AgeAsync(id, TimeSpan.FromSeconds(30));

        var result = await host.ReconcileAsync();

        var payment = await host.PaymentAsync(id);
        var record = await stub.RecordAsync(payment.TransactionId);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(timedOut.Status, Is.EqualTo(PaymentStatus.Unknown));
            Assert.That(result.Resolved, Is.EqualTo(1));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(payment.ReconcileAttempts, Is.EqualTo(1));
            Assert.That((int)record["submissions"]!, Is.EqualTo(1));
        }
    }

    [Test, Property("Req", "DEC-04")]
    public async Task DispatchBatch_StubStoppedUntilExpiry_FailsAndIsNeverSent()
    {
        // Nothing listens on port 1, so connections are refused.
        using var offline = new DispatchHost(
            postgres.GetConnectionString(), new Uri("http://127.0.0.1:1"), attemptTimeoutSeconds: 10);
        var id = await offline.SubmitAsync();
        await offline.DispatchAsync();
        var released = await offline.OutboxAsync(id);
        await offline.ExpireAsync(id);
        await offline.DispatchAsync();

        await host.MakeDueAsync(id);
        var afterReturn = await host.DispatchAsync();

        var payment = await host.PaymentAsync(id);
        var audit = await host.AuditAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(released.ProcessedAt, Is.Null);
            Assert.That(released.FirstSentAt, Is.Null);
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Failed));
            Assert.That(afterReturn.Claimed, Is.Zero);
            Assert.That(audit, Is.Not.Empty);
            Assert.That(audit.Select(a => a.HttpStatus), Has.All.Null);
        }
    }

    [Test, Property("Req", "ACME-10")]
    public async Task DispatchBatch_RepeatedRateLimit_IsRescheduledThenApproved()
    {
        var id = await host.SubmitAsync(14291);
        var before = TimeProvider.System.GetUtcNow();
        await host.DispatchAsync();
        var released = await host.OutboxAsync(id);
        await host.MakeDueAsync(id);

        await host.DispatchAsync();

        var payment = await host.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(released.ProcessedAt, Is.Null);
            Assert.That(released.LockedUntil, Is.Null);
            Assert.That(released.FirstSentAt, Is.Null);
            Assert.That(released.AvailableAt, Is.GreaterThanOrEqualTo(before.AddSeconds(1)));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
        }
    }

    [Test, Property("Req", "ACME-07")]
    public async Task DispatchBatch_CrashBeforeCommit_ResendsAndAcmeReplays()
    {
        using var crash = new CancellationTokenSource();
        var outcomes = new List<GatewayOutcome>();
        using var crashing = new DispatchHost(
            postgres.GetConnectionString(),
            stub.Client.BaseAddress,
            builder => builder.Services.AddTransient<IAcmeClientService>(provider => new CrashingAcmeClient(
                provider.GetRequiredService<ITypedHttpClientFactory<AcmeClientService>>().CreateClient(
                    provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IAcmeClientService))),
                crash,
                outcomes)));
        var id = await crashing.SubmitAsync();
        await crashing.DispatchAsync(crash.Token);
        var abandoned = await crashing.OutboxAsync(id);
        await crashing.MakeDueAsync(id);

        await crashing.DispatchAsync();

        var payment = await host.PaymentAsync(id);
        var record = await stub.RecordAsync(payment.TransactionId);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(abandoned.ProcessedAt, Is.Null);
            Assert.That(abandoned.LockedUntil, Is.Not.Null, "a cut-off row keeps its lease");
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That((int)record["submissions"]!, Is.EqualTo(2));
            Assert.That((bool)record["charged"]!, Is.True);
            Assert.That(
                outcomes.Select(o => ((Approved)o.Value!).ReconId),
                Is.All.EqualTo((string)record["reconId"]!));
        }
    }

    [Test, Property("Req", "REQ-34")]
    public async Task Worker_StoppedDuringASlowCall_FinishesIt()
    {
        using var worker = new DispatchHost(
            postgres.GetConnectionString(), stub.Client.BaseAddress, attemptTimeoutSeconds: 10, runWorker: true);
        // The stub holds this token's response for 2 s.
        var id = await worker.SubmitAsync(token: "tok_advice_first");
        var transactionId = (await worker.PaymentAsync(id)).TransactionId;
        await worker.StartAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while ((int)(await stub.RecordAsync(transactionId))["submissions"]! == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
        }

        await worker.StopAsync();

        var payment = await host.PaymentAsync(id);
        var record = await stub.RecordAsync(transactionId);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That((int)record["submissions"]!, Is.EqualTo(1));
            Assert.That((bool)record["charged"]!, Is.True);
        }
    }

    [Test, Property("Req", "DEC-13")]
    public async Task DispatchBatch_StoredTraceParent_JoinsTheRequestsTrace()
    {
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "Zapper.Payments" or "test",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        using var source = new ActivitySource("test");
        Guid id;
        ActivityTraceId trace;
        using (var request = source.StartActivity("request", ActivityKind.Server))
        {
            trace = request!.TraceId;
            id = await host.SubmitAsync();
        }

        await host.DispatchAsync();

        var transactionId = (await host.PaymentAsync(id)).TransactionId;
        var dispatch = spans.Single(s => s.OperationName == "outbox.dispatch" && Equals(s.GetTagItem("payment.id"), id));
        var call = spans.Single(s => s.OperationName == "acme.submit_payment"
            && Equals(s.GetTagItem("acme.transaction_id"), transactionId));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dispatch.TraceId, Is.EqualTo(trace));
            Assert.That(call.TraceId, Is.EqualTo(trace));
        }
    }

    [Test, Property("Req", "DEC-15")]
    public async Task Reconcile_PartialApprovalKnownOnlyByAdvice_ConfirmsTheAmount()
    {
        var id = await host.SubmitAsync(17779, "tok_partial_auth");
        await host.DispatchAsync();
        await host.ApproveByAdviceAsync(id);
        var advised = await host.PaymentAsync(id);
        await Task.Delay(AcmeStubHost.Hang);
        await host.AgeAsync(id, TimeSpan.FromSeconds(30));

        await host.ReconcileAsync();

        var payment = await host.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(advised.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(advised.AuthorisedAmount, Is.Null);
            Assert.That(payment.AuthorisedAmount, Is.EqualTo(8889));
        }
    }
}
