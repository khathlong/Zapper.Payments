using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Zapper.Payments.Application.Interfaces.Notifications;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.IntegrationTests.Stub;
using Zapper.Payments.IntegrationTests.Dispatch;

namespace Zapper.Payments.IntegrationTests.Webhooks;

/// <summary>Spec 03: applying stored notifications to payments.</summary>
[TestFixture]
public sealed class InboxProcessingTests
{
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

    [Test]
    [Property("Req", "REQ-21"), Property("Req", "REQ-23")]
    public async Task Refund_WhileThePaymentIsUnknown_IsAppliedOnceTheApprovalIsFound()
    {
        var timedOut = await host.SendAsync(17777);
        await host.Stub.TriggerStatusAsync(new { reference = timedOut.OrderNumber, type = "Refund", amount = 17777 });
        await host.ProcessAsync();
        var held = await host.Worker.PaymentAsync(timedOut.Id);
        var view = await host.Client.GetFromJsonAsync<JsonNode>($"/payments/{timedOut.AppPaymentId}");
        await Task.Delay(AcmeStubHost.Hang);
        await host.Worker.AgeAsync(timedOut.Id, TimeSpan.FromSeconds(30));

        await host.Worker.ReconcileAsync();

        var payment = await host.Worker.PaymentAsync(timedOut.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(held.Status, Is.EqualTo(PaymentStatus.Unknown));
            Assert.That(view!["status"]!.ToString(), Is.EqualTo("Processing"));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Refunded));
        }
    }

    [Test, Property("Req", "REQ-22"), Property("Req", "ACME-16")]
    public async Task Reversal_OfAnApprovedPayment_Reverses()
    {
        var sent = await host.SendAsync();
        await host.Stub.TriggerStatusAsync(new { reference = sent.OrderNumber, type = "Reversal", amount = 1999 });
        await host.WaitForInboxAsync(2);

        await host.ProcessAsync();

        var payment = await host.Worker.PaymentAsync(sent.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Reversed));
            Assert.That(payment.ReversedAmount, Is.EqualTo(1999));
        }
    }

    [Test, Property("Req", "ACME-16")]
    public async Task Refund_NotApprovedByTheSwitch_IsRecordedAndChangesNothing()
    {
        var sent = await host.SendAsync();
        await host.Stub.TriggerStatusAsync(
            new { reference = sent.OrderNumber, type = "Refund", amount = 500, approved = false });
        await host.WaitForInboxAsync(2);

        await host.ProcessAsync();

        var payment = await host.Worker.PaymentAsync(sent.Id);
        var events = await host.EventsAsync(sent.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(events.Select(e => e.EventType), Does.Contain(PaymentEventType.RefundNotApplied));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(payment.RefundedAmount, Is.Zero);
        }
    }

    [TestCase("8B67BF88-0000-0000-0000-000000000000")]
    [TestCase(null)]
    [Property("Req", "DEC-08")]
    public async Task Advice_ForAnotherMerchant_IsParkedAndNotApplied(string? merchantId)
    {
        var id = await host.Worker.SubmitAsync();
        var advice = WebhookHost.Advice(await host.Worker.PaymentAsync(id));
        advice["MerchantID"] = merchantId;
        using var response = await host.PostAdviceAsync(advice);

        await host.ProcessAsync();

        var row = (await host.InboxAsync()).Single();
        var events = await host.EventsAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Parked));
            Assert.That(row.ParkedReason, Is.EqualTo("merchant-mismatch"));
            Assert.That(events, Has.Count.EqualTo(1));
        }
    }

    [Test, Property("Req", "REQ-21")]
    public async Task Advice_BeforeItsPaymentExists_IsRetriedThenApplied()
    {
        using var response = await host.PostAdviceAsync(WebhookHost.Advice("late-payment"));
        await host.ProcessAsync();
        var waiting = (await host.InboxAsync()).Single();
        var tooSoon = await host.ProcessAsync();
        var id = await host.Worker.SubmitAsync();
        await host.Worker.ExecuteAsync($"UPDATE payments SET transaction_id = 'late-payment' WHERE id = {id}");
        await host.MakeInboxDueAsync();

        await host.ProcessAsync();

        var row = (await host.InboxAsync()).Single();
        var payment = await host.Worker.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(waiting.Status, Is.EqualTo(InboxStatus.Pending));
            Assert.That(waiting.NotFoundAttempts, Is.EqualTo(1));
            Assert.That(waiting.LockedUntil, Is.Null);
            Assert.That(waiting.AvailableAt, Is.GreaterThan(waiting.ReceivedAt.AddSeconds(4)));
            Assert.That(tooSoon.Claimed, Is.Zero);
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Processed));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
        }
    }

    [Test, Property("Req", "REQ-21")]
    public async Task Advice_StillWithoutAPaymentAfterADay_IsParked()
    {
        using var response = await host.PostAdviceAsync(WebhookHost.Advice("nobody"));
        await host.Worker.ExecuteAsync($"UPDATE inbox_messages SET received_at = now() - interval '25 hours'");

        await host.ProcessAsync();

        var row = (await host.InboxAsync()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Parked));
            Assert.That(row.ParkedReason, Is.EqualTo("payment-not-found"));
        }
    }

    [Test, Property("Req", "ACME-14")]
    public async Task Advice_WithoutAResponseCode_BecomesAnAnomaly()
    {
        var id = await host.Worker.SubmitAsync();
        var advice = WebhookHost.Advice(await host.Worker.PaymentAsync(id));
        advice.Remove("ResponseCode");
        using var response = await host.PostAdviceAsync(advice);

        await host.ProcessAsync();

        var row = (await host.InboxAsync()).Single();
        var payment = await host.Worker.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Processed));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Pending));
            Assert.That(payment.AttentionReasons, Is.EqualTo("missing-response-code"));
        }
    }

    [Test, Property("Req", "ACME-05")]
    public async Task Advice_WithUnknownFields_IsProcessed()
    {
        var id = await host.Worker.SubmitAsync();
        var advice = WebhookHost.Advice(await host.Worker.PaymentAsync(id));
        advice["SomethingNew"] = new JsonObject { ["nested"] = new JsonArray(1, 2) };
        using var response = await host.PostAdviceAsync(advice);

        await host.ProcessAsync();

        var payment = await host.Worker.PaymentAsync(id);
        Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
    }

    [Test, Property("Req", "REQ-16")]
    public async Task ProcessBatch_TwoProcessorsAtOnce_ApplyEachRowOnce()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 10; i++)
        {
            var id = await host.Worker.SubmitAsync();
            ids.Add(id);
            using var response = await host.PostAdviceAsync(WebhookHost.Advice(await host.Worker.PaymentAsync(id)));
        }

        using var other = new DispatchHost(postgres.GetConnectionString());
        var results = await Task.WhenAll(
            host.ProcessAsync(),
            other.Services.GetRequiredService<IInboxProcessorService>().ProcessBatchAsync(20, CancellationToken.None));

        var rows = await host.InboxAsync();
        var applied = new List<int>();
        foreach (var id in ids)
        {
            applied.Add((await host.EventsAsync(id)).Count(e => e.Source == PaymentEventSource.PaymentAdvice));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results.Sum(r => r.Claimed), Is.EqualTo(10));
            Assert.That(results.Sum(r => r.Processed), Is.EqualTo(10));
            Assert.That(rows.Select(r => r.Status), Is.All.EqualTo(InboxStatus.Processed));
            Assert.That(applied, Is.All.EqualTo(1));
        }
    }

    [Test, Property("Req", "DEC-15")]
    public async Task Advice_AfterAPartialApproval_KeepsTheAuthorisedAmount()
    {
        var sent = await host.SendAsync(2000, "tok_partial_auth");
        await host.WaitForInboxAsync(1);

        await host.ProcessAsync();

        var row = (await host.InboxAsync()).Single();
        var payment = await host.Worker.PaymentAsync(sent.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Processed));
            Assert.That(payment.AuthorisedAmount, Is.EqualTo(1000));
        }
    }

    [Test, Property("Req", "DEC-15")]
    public async Task Advice_BeforeAnyResponse_LeavesTheAuthorisedAmountUnconfirmed()
    {
        var id = await host.Worker.SubmitAsync(2000);
        using var response = await host.PostAdviceAsync(WebhookHost.Advice(await host.Worker.PaymentAsync(id)));

        await host.ProcessAsync();

        var payment = await host.Worker.PaymentAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(payment.AuthorisedAmount, Is.Null);
            Assert.That(payment.NextReconcileAt, Is.Not.Null);
        }
    }

    [Test, Property("Req", "REQ-15")]
    public async Task Advice_AfterADecline_KeepsTheCardholderMessage()
    {
        var sent = await host.SendAsync(token: "tok_decline_51");
        await host.WaitForInboxAsync(1);

        await host.ProcessAsync();

        var payment = await host.Worker.PaymentAsync(sent.Id);
        var events = await host.EventsAsync(sent.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(events.Select(e => e.Source), Does.Contain(PaymentEventSource.PaymentAdvice));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Declined));
            Assert.That(payment.ClientMessage, Is.EqualTo("There was not enough money in the account."));
        }
    }

    [Test, Property("Req", "REQ-28"), Property("Req", "REQ-15")]
    public async Task ProcessedNotification_KeepsWhatArrivedAndHasItsEvent()
    {
        var id = await host.Worker.SubmitAsync();
        var status = WebhookHost.Status(await host.Worker.PaymentAsync(id), 500);
        using var response = await host.PostStatusAsync(status);

        await host.ProcessAsync();

        var row = (await host.InboxAsync()).Single();
        var keys = (await host.EventsAsync(id)).Select(e => e.SourceEventKey);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.RawBody, Is.EqualTo(status.ToJsonString()));
            Assert.That(row.Source, Is.EqualTo(InboxSource.TransactionStatus));
            Assert.That(row.DedupeKey, Is.EqualTo(status["transactionUUID"]!.ToString()));
            Assert.That(row.ProcessedAt, Is.GreaterThanOrEqualTo(row.ReceivedAt));
            Assert.That(keys, Does.Contain($"status:{status["transactionUUID"]}"));
        }
    }

    [Test, Property("Req", "DEC-13")]
    public async Task ProcessBatch_StoredTraceParent_IsTheParentOfTheProcessingSpan()
    {
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Zapper.Payments",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        var id = await host.Worker.SubmitAsync();
        using var response = await host.PostAdviceAsync(WebhookHost.Advice(await host.Worker.PaymentAsync(id)));
        var stored = (await host.InboxAsync()).Single().TraceParent;

        await host.ProcessAsync();

        var span = spans.Single(s => s.OperationName == "inbox.process" && Equals(s.GetTagItem("payment.id"), id));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored, Is.Not.Null);
            Assert.That(span.ParentId, Is.EqualTo(stored));
        }
    }

    [Test, Property("Req", "ACME-16")]
    public async Task Refund_OfNothing_IsAnAnomalyAndChangesNoTotals()
    {
        var sent = await host.SendAsync();
        using var response = await host.PostStatusAsync(WebhookHost.Status(sent, 0));

        await host.ProcessAsync();

        var payment = await host.Worker.PaymentAsync(sent.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.RefundedAmount, Is.Zero);
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Approved));
            Assert.That(payment.AttentionReasons, Does.Contain("invalid-adjustment-amount"));
        }
    }

    [Test, Property("Req", "REQ-15")]
    public async Task Refund_InAnotherCurrency_IsAnAnomalyInsteadOfARefund()
    {
        var sent = await host.SendAsync();
        var status = WebhookHost.Status(sent, 500);
        status["currencyCode"] = "USD";
        using var response = await host.PostStatusAsync(status);

        await host.ProcessAsync();

        var payment = await host.Worker.PaymentAsync(sent.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.RefundedAmount, Is.Zero);
            Assert.That(payment.AttentionReasons, Does.Contain("currency-mismatch"));
        }
    }

    [Test, Property("Req", "REQ-15")]
    public async Task Advice_ThatKeepsFailing_IsRetriedTenTimesThenParked()
    {
        var id = await host.Worker.SubmitAsync();
        var advice = WebhookHost.Advice(await host.Worker.PaymentAsync(id));
        // Postgres cannot store a NUL character.
        advice["AuthCode"] = "\0";
        using var response = await host.PostAdviceAsync(advice);
        await host.ProcessAsync();
        var first = (await host.InboxAsync()).Single();
        await host.Worker.ExecuteAsync($"UPDATE inbox_messages SET failure_count = 9");
        await host.MakeInboxDueAsync();

        await host.ProcessAsync();

        var row = (await host.InboxAsync()).Single();
        var events = await host.EventsAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Status, Is.EqualTo(InboxStatus.Pending));
            Assert.That(first.FailureCount, Is.EqualTo(1));
            Assert.That(first.NotFoundAttempts, Is.Zero);
            Assert.That(first.LastError, Is.Not.Empty);
            Assert.That(row.Status, Is.EqualTo(InboxStatus.Parked));
            Assert.That(row.ParkedReason, Is.EqualTo("processing-failed"));
            Assert.That(events, Has.Count.EqualTo(1));
        }
    }

    [Test, Property("Req", "REQ-15"), Property("Req", "DEC-03")]
    public async Task Worker_Running_ProcessesStoredNotifications()
    {
        using var worker = new DispatchHost(postgres.GetConnectionString(), runWorker: true);
        using var response = await host.PostAdviceAsync(WebhookHost.Advice("nobody"));

        await worker.StartAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while ((await host.InboxAsync()).Single().NotFoundAttempts == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
        }

        await worker.StopAsync();
    }
}
