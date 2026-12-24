using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Zapper.Payments.Api.Options;
using Zapper.Payments.Api.Services.Security;

namespace Zapper.Payments.IntegrationTests.Stub;

/// <summary>Spec 07: the stub behaves as sections 4 and 5 describe.</summary>
[TestFixture]
public sealed class AcmeStubScenarioTests
{
    private AcmeStubHost stub = null!;

    [SetUp]
    public async Task StartAsync() => stub = await AcmeStubHost.StartAsync();

    [TearDown]
    public async Task StopAsync() => await stub.DisposeAsync();

    [TestCase("tok_approve", "00", "Approved.")]
    [TestCase("tok_decline_51", "51", "There was not enough money in the account.")]
    [TestCase("tok_decline_05", "05", "Your bank declined this payment.")]
    [TestCase("tok_retryable_91", "91", "The bank could not be reached. Please try again.")]
    [Property("Req", "REQ-04"), Property("Req", "ACME-14")]
    public async Task Submit_CardToken_DecidesTheOutcomeAndSendsOneAdvice(string token, string code, string message)
    {
        var body = await SendAsync(AcmeStubHost.Payment(token));
        var advices = await stub.AdvicesAsync(1);

        var advice = JsonNode.Parse(advices.First().Body)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(body["PaymentResponse"]!["TransactionStatus"]!.ToString(), Is.EqualTo("Success"));
            Assert.That(body["PaymentResponse"]!["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo(code));
            Assert.That(body["PaymentResponse"]!["ResponseDetail"]!["ClientMessage"]!.ToString(), Is.EqualTo(message));
            Assert.That(advices, Has.Count.EqualTo(1));
            Assert.That(advice["ResponseCode"]!.ToString(), Is.EqualTo(code));
            Assert.That(advices.First().Authorization, Is.EqualTo("Basic " + Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"{AcmeStubHost.AdviceUsername}:{AcmeStubHost.AdvicePassword}"))));
        }
    }

    [Test, Property("Req", "REQ-04"), Property("Req", "ACME-18")]
    public async Task Submit_DuplicateAdviceToken_DeliversTheAdviceThreeTimes()
    {
        var payment = AcmeStubHost.Payment("tok_duplicate_advice");
        await SendAsync(payment);

        var advices = await stub.AdvicesAsync(3);

        var record = await stub.RecordAsync(Id(payment));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(advices, Has.Count.EqualTo(3));
            Assert.That(advices.Select(a => Encoding.UTF8.GetString(a.Body)).Distinct(), Has.Exactly(1).Items);
            Assert.That(record["adviceDeliveries"]!.GetValue<int>(), Is.EqualTo(3));
        }
    }

    [Test, Property("Req", "REQ-04"), Property("Req", "ACME-17")]
    public async Task Submit_PartialAuthToken_AuthorisesHalfAndAdvisesTheRequestedAmount()
    {
        var body = await SendAsync(AcmeStubHost.Payment("tok_partial_auth", 1999));
        var advice = JsonNode.Parse((await stub.AdvicesAsync(1)).First().Body)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(body["PaymentResponse"]!["AuthAmount"]!.GetValue<long>(), Is.EqualTo(999));
            Assert.That(advice["Amount"]!.GetValue<long>(), Is.EqualTo(1999));
        }
    }

    [Test, Property("Req", "ACME-18")]
    public async Task Submit_AdviceFirstToken_DeliversTheAdviceBeforeResponding()
    {
        var started = TimeProvider.System.GetTimestamp();

        using var response = await stub.SubmitAsync(AcmeStubHost.Payment("tok_advice_first"));
        var advicesAtResponse = stub.Receiver.Advices.Count;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(advicesAtResponse, Is.EqualTo(1));
            Assert.That(TimeProvider.System.GetElapsedTime(started), Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(1.9)));
        }
    }

    [Test, Property("Req", "ACME-12"), Property("Req", "ACME-13")]
    public async Task Submit_AmountEnding7777_HangsThenResolvesByQueryWithoutAdvice()
    {
        var payment = AcmeStubHost.Payment(amount: 17777);

        var timedOut = await stub.TimesOutAsync(payment);
        var during = await QueryBodyAsync(Id(payment));
        await Task.Delay(AcmeStubHost.Hang);
        var after = await QueryBodyAsync(Id(payment));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(timedOut, Is.True);
            Assert.That(during["TransactionStatus"]!.ToString(), Is.EqualTo("Processing"));
            Assert.That(during["AuthCode"]!.ToString(), Is.Empty);
            Assert.That(after["TransactionStatus"]!.ToString(), Is.EqualTo("Success"));
            Assert.That(after["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo("00"));
            Assert.That(after["AuthAmount"]!.GetValue<long>(), Is.EqualTo(17777));
            Assert.That(stub.Receiver.Advices, Is.Empty);
        }
    }

    [Test, Property("Req", "DEC-15")]
    public async Task Submit_AmountEnding7779WithPartialAuth_AdvisesThenHangsAndTheQueryHasTheAuthorisedAmount()
    {
        var payment = AcmeStubHost.Payment("tok_partial_auth", 7779);

        var timedOut = await stub.TimesOutAsync(payment);
        var advices = await stub.AdvicesAsync(1);
        var queried = await QueryBodyAsync(Id(payment));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(timedOut, Is.True);
            Assert.That(JsonNode.Parse(advices.Single().Body)!["Amount"]!.GetValue<long>(), Is.EqualTo(7779));
            Assert.That(queried["TransactionStatus"]!.ToString(), Is.EqualTo("Success"));
            Assert.That(queried["AuthAmount"]!.GetValue<long>(), Is.EqualTo(3889));
        }
    }

    [Test, Property("Req", "REQ-04"), Property("Req", "ACME-12")]
    public async Task Submit_AmountEnding7778_HangsAndRecordsNothing()
    {
        var payment = AcmeStubHost.Payment(amount: 7778);

        var timedOut = await stub.TimesOutAsync(payment);
        using var query = await stub.QueryAsync(Id(payment));
        var record = await stub.RecordAsync(Id(payment));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(timedOut, Is.True);
            Assert.That(query.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(record["submissions"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(record["charged"]!.GetValue<bool>(), Is.False);
            Assert.That(stub.Receiver.Advices, Is.Empty);
        }
    }

    [TestCase(4290, 1, "1")]
    [TestCase(4291, 4, "1")]
    [TestCase(4292, 1, "30")]
    [Property("Req", "ACME-10"), Property("Req", "REQ-04")]
    public async Task Submit_RateLimitedAmount_Returns429ThenApproves(int amount, int refusals, string retryAfter)
    {
        var payment = AcmeStubHost.Payment(amount: amount);

        for (var call = 0; call < refusals; call++)
        {
            using var refused = await stub.SubmitAsync(payment);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
                Assert.That(refused.Headers.RetryAfter?.ToString(), Is.EqualTo(retryAfter));
            }
        }

        var body = await SendAsync(payment);
        var record = await stub.RecordAsync(Id(payment));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(body["PaymentResponse"]!["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo("00"));
            Assert.That(record["submissions"]!.GetValue<int>(), Is.EqualTo(refusals + 1));
        }
    }

    [Test, Property("Req", "ACME-10")]
    public async Task Submit_AmountEnding5030_Always503()
    {
        var payment = AcmeStubHost.Payment(amount: 5030);

        for (var call = 0; call < 3; call++)
        {
            using var response = await stub.SubmitAsync(payment);
            var body = await AcmeStubHost.JsonAsync(response);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                Assert.That(body["PaymentResponse"]!["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo("E50"));
            }
        }
    }

    [TestCase(999)]
    [TestCase(1999)]
    [TestCase(429)]
    [TestCase(503)]
    [Property("Req", "REQ-04")]
    public async Task Submit_FormerThreeDigitTrigger_ApprovesAtOnce(int amount)
    {
        var body = await SendAsync(AcmeStubHost.Payment(amount: amount));

        Assert.That(body["PaymentResponse"]!["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo("00"));
    }

    [Test, Property("Req", "ACME-07")]
    public async Task Submit_SameTransactionIdAgain_ReplaysTheOutcomeWithoutASecondCharge()
    {
        var payment = AcmeStubHost.Payment();

        var first = (await SendAsync(payment))["PaymentResponse"]!;
        await stub.AdvicesAsync(1);
        var second = (await SendAsync(payment))["PaymentResponse"]!;
        var advices = await stub.AdvicesAsync(1);
        var record = await stub.RecordAsync(Id(payment));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.ToJsonString(), Is.EqualTo(first.ToJsonString()));
            Assert.That(advices, Has.Count.EqualTo(1));
            Assert.That(record["transactionId"]!.ToString(), Is.EqualTo(Id(payment)));
            Assert.That(record["submissions"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(record["charged"]!.GetValue<bool>(), Is.True);
            Assert.That(record["outcome"]!.ToString(), Is.EqualTo("00"));
            Assert.That(record["reconId"]!.ToString(), Is.EqualTo(first["ReconID"]!.ToString()));
        }
    }

    [Test, Property("Req", "ACME-07")]
    public async Task Record_UnknownTransaction_ReportsZeroCounts()
    {
        var record = await stub.RecordAsync("never-sent");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(record["submissions"]!.GetValue<int>(), Is.Zero);
            Assert.That(record["adviceDeliveries"]!.GetValue<int>(), Is.Zero);
            Assert.That(record["charged"]!.GetValue<bool>(), Is.False);
            Assert.That(record["outcome"], Is.Null);
        }
    }

    [Test, Property("Req", "ACME-08")]
    public async Task Submit_ReusedRrn_IsE09WithTheHoldingTransactionId()
    {
        var first = AcmeStubHost.Payment(orderNumber: "ZP0000000077");
        await SendAsync(first);

        using var response = await stub.SubmitAsync(AcmeStubHost.Payment(orderNumber: "ZP0000000077"));
        var body = (await AcmeStubHost.JsonAsync(response))["PaymentResponse"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(body["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo("E09"));
            Assert.That(body["TransactionID"]!.ToString(), Is.EqualTo(Id(first)));
        }
    }

    [Test, Property("Req", "REQ-04")]
    public async Task Submit_WrongKeyOrMissingField_IsRefused()
    {
        using var unauthorised = await stub.SubmitAsync(AcmeStubHost.Payment(), apiKey: "wrong");
        var incomplete = AcmeStubHost.Payment();
        incomplete.Remove("Card");
        using var invalid = await stub.SubmitAsync(incomplete);

        var unauthorisedBody = await AcmeStubHost.JsonAsync(unauthorised);
        var invalidBody = await AcmeStubHost.JsonAsync(invalid);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(unauthorised.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(unauthorisedBody["PaymentResponse"]!["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo("E02"));
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(invalidBody["PaymentResponse"]!["ResponseDetail"]!["Code"]!.ToString(), Is.EqualTo("E01"));
        }
    }

    [Test, Property("Req", "ACME-10")]
    public async Task Submit_MoreThanTwentyInOneSecond_IsRateLimited()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 45).Select(_ => stub.SubmitAsync(AcmeStubHost.Payment())));

        var limited = responses.Where(r => r.StatusCode == HttpStatusCode.TooManyRequests).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(limited, Is.Not.Empty);
            Assert.That(limited.Select(r => r.Headers.RetryAfter?.ToString()), Is.All.EqualTo("1"));
        }

        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Test, Property("Req", "ACME-15")]
    public async Task TriggerStatus_Reference_SendsASignedWebhookAndRedeliversItUnchanged()
    {
        var sent = await stub.TriggerStatusAsync(
            new { reference = "ZP0000000042", type = "Refund", amount = 500, approved = true });
        var uuid = sent["transactionUuid"]!.ToString();
        await stub.TriggerStatusAsync(
            new { reference = "ZP0000000042", type = "Refund", amount = 500, approved = true, transactionUuid = uuid });

        var webhooks = stub.Receiver.Statuses.ToList();
        var verifier = new HmacSignatureVerifierService(
            Options.Create(new WebhookOptions { WebhookSecret = AcmeStubHost.WebhookSecret }));
        var body = JsonNode.Parse(webhooks[0].Body)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(webhooks, Has.Count.EqualTo(2));
            Assert.That(verifier.IsValid(webhooks[0].Body, webhooks[0].Signature), Is.True);
            Assert.That(webhooks[1].Body, Is.EqualTo(webhooks[0].Body));
            Assert.That(body["transactionUUID"]!.ToString(), Is.EqualTo(uuid));
            Assert.That(body["rrn"]!.ToString(), Is.EqualTo("ZP0000000042"));
            Assert.That(body["transactionType"]!.ToString(), Is.EqualTo("Refund"));
            Assert.That(body["transactionAmount"]!.GetValue<long>(), Is.EqualTo(500));
            Assert.That(body["txResultCode"]!.ToString(), Is.EqualTo("00"));
            Assert.That(body["isApproved"]!.GetValue<bool>(), Is.True);
        }
    }

    [Test, Property("Req", "ACME-05")]
    public async Task Responses_AndNotifications_CarryAnExtraStubVersionField()
    {
        var payment = AcmeStubHost.Payment();

        var submitted = await SendAsync(payment);
        using var query = await stub.QueryAsync(Id(payment));
        var queried = await AcmeStubHost.JsonAsync(query);
        using var refused = await stub.SubmitAsync(AcmeStubHost.Payment(), apiKey: "wrong");
        var error = await AcmeStubHost.JsonAsync(refused);
        var advice = JsonNode.Parse((await stub.AdvicesAsync(1)).First().Body)!;
        await stub.TriggerStatusAsync(new { reference = "ZP0000000042", type = "Reversal", amount = 1, approved = true });
        var status = JsonNode.Parse(stub.Receiver.Statuses.Single().Body)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(submitted["StubVersion"], Is.Not.Null);
            Assert.That(queried["StubVersion"], Is.Not.Null);
            Assert.That(error["StubVersion"], Is.Not.Null);
            Assert.That(advice["StubVersion"], Is.Not.Null);
            Assert.That(status["stubVersion"], Is.Not.Null);
        }
    }

    [Test, Property("Req", "REQ-25")]
    public void Readme_Catalogue_ListsEveryTriggerAndControlEndpoint()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Zapper.Payments.slnx")))
        {
            root = root.Parent!;
        }

        var readme = File.ReadAllText(Path.Combine(root.FullName, "src", "Acme.Stub", "README.md"));

        string[] entries =
        [
            "tok_approve", "tok_decline_51", "tok_decline_05", "tok_retryable_91", "tok_duplicate_advice",
            "tok_partial_auth", "tok_advice_first", "7777", "7778", "7779", "4290", "4291", "4292", "5030",
            "GET /_stub/transactions/{transactionId}", "POST /_stub/transaction-status", "GET /health",
            "ACME_STUB_HANG_SECONDS", "ACME_STUB_ADVICE_DELAY_MS",
        ];
        Assert.That(entries.Where(entry => !readme.Contains(entry, StringComparison.Ordinal)), Is.Empty);
    }

    private static string Id(JsonObject payment) => payment["TransactionID"]!.ToString();

    private async Task<JsonNode> SendAsync(JsonObject payment)
    {
        using var response = await stub.SubmitAsync(payment);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return await AcmeStubHost.JsonAsync(response);
    }

    private async Task<JsonNode> QueryBodyAsync(string transactionId)
    {
        using var response = await stub.QueryAsync(transactionId);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await AcmeStubHost.JsonAsync(response))["PaymentResponse"]!;
    }
}
