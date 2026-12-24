using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Testcontainers.PostgreSql;
using Zapper.Payments.Api.Handlers;
using Zapper.Payments.Application.Constants;
using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.IntegrationTests;

[TestFixture]
public sealed class PaymentApiTests
{
    private const string SubMerchantId = "ZAP0004182";
    private const string CustomerId = "cust-001";
    private static readonly Guid CardId = Guid.Parse("01900000-0000-7000-8000-0000000000a1");
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 15, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly Mock<IAcmeClientService> acme = new(MockBehavior.Strict);
    private WebApplicationFactory<GlobalExceptionHandler> factory = null!;
    private HttpClient client = null!;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        await postgres.StartAsync();

        factory = new WebApplicationFactory<GlobalExceptionHandler>().WithWebHostBuilder(web =>
        {
            web.UseSetting("PAYMENTS_DB_CONNECTION", postgres.GetConnectionString());
            web.UseSetting("ACME_MERCHANT_ID", "8B67BF88-BB8D-4EB5-ADFC-0F5C97C7ED67");
            web.UseSetting("ACME_ADVICE_USERNAME", "acme-advice");
            web.UseSetting("ACME_ADVICE_PASSWORD", "test-password");
            web.UseSetting("ACME_WEBHOOK_SECRET", "test-secret");
            web.UseSetting("PAYMENT_SUBMISSION_EXPIRY_SECONDS", "60");
            web.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
                services.AddSingleton(acme.Object);
            });
        });
        client = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = Db(scope);
        await db.Database.MigrateAsync();
        db.SubMerchants.Add(new SubMerchant
        {
            Id = SubMerchantId,
            TradingName = "Cafe del Sol",
            City = "Cape Town",
            Region = "WC",
            Country = "ZA",
            MerchantCategoryCode = "5812",
            CreatedAt = Now,
        });
        db.StoredCards.Add(Card(CardId, CustomerId, isActive: true));
        db.StoredCards.Add(Card(Guid.CreateVersion7(), "cust-inactive", isActive: false));
        await db.SaveChangesAsync();
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        client?.Dispose();
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }

        await postgres.DisposeAsync();
    }

    [Test]
    [Property("Req", "REQ-12"), Property("Req", "REQ-13"), Property("Req", "DEC-01")]
    public async Task Post_NewPayment_IsAcceptedAndRecordedWithoutCallingAcme()
    {
        var id = NewId();

        using var response = await PostAsync(Body(id));

        var (payment, events, outbox) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/payments/{id}"));
            Assert.That(response.Headers.RetryAfter?.Delta, Is.EqualTo(TimeSpan.FromSeconds(1)));
            Assert.That(payment!.Status, Is.EqualTo(PaymentStatus.Pending));
            Assert.That(events.Select(e => e.EventType), Is.EqualTo(new[] { PaymentEventType.Created }));
            Assert.That(outbox, Has.Count.EqualTo(1));
            Assert.That(outbox[0].Type, Is.EqualTo(OutboxMessageType.SubmitPayment));
            Assert.That(
                JsonNode.Parse(outbox[0].Payload)!["paymentId"]!.GetValue<Guid>(),
                Is.EqualTo(payment.Id));
            Assert.That(outbox[0].AvailableAt, Is.EqualTo(Now));
            Assert.That(outbox[0].ExpiresAt, Is.EqualTo(Now.AddSeconds(60)));
            Assert.That(acme.Invocations, Is.Empty);
        }
    }

    [Test, Property("Req", "REQ-19")]
    public async Task Post_SameRequestAgain_ReturnsTheSamePaymentAndCreatesNothing()
    {
        var id = NewId();
        using var first = await PostAsync(Body(id));
        var created = await JsonAsync(first);

        using var second = await PostAsync(Body(id));
        var replayed = await JsonAsync(second);

        var (_, events, outbox) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(second.Headers.Location?.ToString(), Is.EqualTo($"/payments/{id}"));
            Assert.That(second.Headers.RetryAfter?.Delta, Is.EqualTo(TimeSpan.FromSeconds(1)));
            Assert.That(replayed["reference"]!.ToString(), Is.EqualTo(created["reference"]!.ToString()));
            Assert.That(events, Has.Count.EqualTo(1));
            Assert.That(outbox, Has.Count.EqualTo(1));
        }
    }

    [Test, Property("Req", "DEC-06")]
    public async Task Post_SameIdDifferentAmount_IsAConflictAndChangesNothing()
    {
        var id = NewId();
        using var first = await PostAsync(Body(id));

        using var second = await PostAsync(Body(id, amount: 2000));
        var problem = await JsonAsync(second);

        var (payment, events, outbox) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem["type"]!.ToString(), Is.EqualTo(ProblemTypes.IdempotencyConflict));
            Assert.That(problem["appPaymentId"]!.ToString(), Is.EqualTo(id));
            Assert.That(payment!.Amount, Is.EqualTo(1999));
            Assert.That(events, Has.Count.EqualTo(1));
            Assert.That(outbox, Has.Count.EqualTo(1));
        }
    }

    [Test, Property("Req", "REQ-19")]
    public async Task Post_TenIdenticalConcurrentSubmissions_CreateExactlyOnePayment()
    {
        var id = NewId();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostAsync(Body(id))));

        var references = new HashSet<string>();
        foreach (var response in responses)
        {
            references.Add((await JsonAsync(response))["reference"]!.ToString());
        }

        var (_, events, outbox) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                responses.Select(r => r.StatusCode),
                Is.All.AnyOf(HttpStatusCode.Accepted, HttpStatusCode.OK));
            Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.Accepted), Is.EqualTo(1));
            Assert.That(references, Has.Count.EqualTo(1));
            Assert.That(events, Has.Count.EqualTo(1));
            Assert.That(outbox, Has.Count.EqualTo(1));
        }

        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [TestCase("cust-unknown", SubMerchantId, ProblemTypes.UnknownCustomer)]
    [TestCase("cust-inactive", SubMerchantId, ProblemTypes.UnknownCustomer)]
    [TestCase(CustomerId, "ZAP9999999", ProblemTypes.UnknownSubMerchant)]
    [Property("Req", "REQ-13"), Property("Req", "DEC-11")]
    public async Task Post_UnknownParty_IsUnprocessableAndStoresNothing(
        string customerId, string subMerchantId, string type)
    {
        var id = NewId();

        using var response = await PostAsync(Body(id, customerId: customerId, subMerchantId: subMerchantId));
        var problem = await JsonAsync(response);

        var (payment, _, _) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(problem["type"]!.ToString(), Is.EqualTo(type));
            Assert.That(payment, Is.Null);
        }
    }

    [TestCase("""{}""", new[] { "appPaymentId", "customerId", "subMerchantId", "amount" })]
    [TestCase(
        """{"appPaymentId":"a b","customerId":"c/d","subMerchantId":"Z-1","amount":0}""",
        new[] { "appPaymentId", "customerId", "subMerchantId", "amount" })]
    [TestCase(
        """{"appPaymentId":"ok","customerId":"cust-001","subMerchantId":"ZAP0004182","amount":100000001}""",
        new[] { "amount" })]
    [Property("Req", "REQ-12")]
    public async Task Post_InvalidInput_ListsEachField(string body, string[] fields)
    {
        using var response = await PostAsync(body);
        var problem = await JsonAsync(response);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(
                problem["errors"]!.AsObject().Select(e => e.Key),
                Is.EquivalentTo(fields).IgnoreCase);
        }
    }

    [Test, Property("Req", "REQ-14"), Property("Req", "DEC-17")]
    public async Task Get_ProcessingPayment_ReturnsTheAppViewAndRetryAfter()
    {
        var id = NewId();
        using var posted = await PostAsync(Body(id));

        using var response = await client.GetAsync(new Uri($"/payments/{id}", UriKind.Relative));
        var body = await JsonAsync(response);

        var (payment, _, _) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Headers.RetryAfter?.Delta, Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(body["status"]!.ToString(), Is.EqualTo("Processing"));
            Assert.That(body["reference"]!.ToString(), Is.EqualTo(payment!.OrderNumber));
            Assert.That(body["currencyCode"]!.ToString(), Is.EqualTo("ZAR"));
            Assert.That(body["authorisedAmount"], Is.Null);
            Assert.That(body.AsObject().ContainsKey("responseCode"), Is.False);
            Assert.That(body.AsObject().ContainsKey("requiresAttention"), Is.False);
        }
    }

    [Test, Property("Req", "REQ-14"), Property("Req", "DEC-17")]
    public async Task Get_SettledPayment_HasNoRetryAfter()
    {
        var id = NewId();
        using var posted = await PostAsync(Body(id));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await Db(scope).Payments
                .Where(p => p.AppPaymentId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.Status, PaymentStatus.Approved)
                    .SetProperty(p => p.AuthorisedAmount, 1999L));
        }

        using var response = await client.GetAsync(new Uri($"/payments/{id}", UriKind.Relative));
        using var replay = await PostAsync(Body(id));
        var body = await JsonAsync(response);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(body["status"]!.ToString(), Is.EqualTo("Approved"));
            Assert.That(body["authorisedAmount"]!.GetValue<long>(), Is.EqualTo(1999));
            Assert.That(response.Headers.RetryAfter, Is.Null);
            Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replay.Headers.RetryAfter, Is.Null);
        }
    }

    [Test, Property("Req", "REQ-14")]
    public async Task Get_UnknownPayment_IsNotFound()
    {
        using var response = await client.GetAsync(new Uri("/payments/no-such-payment", UriKind.Relative));
        var problem = await JsonAsync(response);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(problem["type"]!.ToString(), Is.EqualTo(ProblemTypes.PaymentNotFound));
        }
    }

    [Test, Property("Req", "ACME-07"), Property("Req", "ACME-08"), Property("Req", "DEC-17")]
    public async Task Post_NewPayments_GetTheirOwnTransactionIdAndOrderNumber()
    {
        var (first, second) = (NewId(), NewId());
        using var firstResponse = await PostAsync(Body(first));
        using var secondResponse = await PostAsync(Body(second));
        var body = await JsonAsync(firstResponse);

        var one = (await LoadAsync(first)).Payment!;
        var two = (await LoadAsync(second)).Payment!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Guid.TryParse(one.TransactionId, out _), Is.True);
            Assert.That(one.OrderNumber, Does.Match("^ZP[0-9]{10}$"));
            Assert.That(two.OrderNumber, Is.Not.EqualTo(one.OrderNumber));
            Assert.That(two.TransactionId, Is.Not.EqualTo(one.TransactionId));
            Assert.That(body["reference"]!.ToString(), Is.EqualTo(one.OrderNumber));
        }
    }

    [Test, Property("Req", "DEC-13")]
    public async Task Post_WithTraceContext_CarriesItOnTheOutboxRow()
    {
        var id = NewId();
        var traceId = ActivityTraceId.CreateRandom().ToHexString();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = Json(Body(id)),
        };
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-01");

        using var response = await client.SendAsync(request);

        var (_, _, outbox) = await LoadAsync(id);
        Assert.That(outbox.Single().TraceParent, Does.Contain(traceId));
    }

    [Test, Property("Req", "DEC-12")]
    public async Task Post_WithACurrencyCode_IgnoresItAndStoresZar()
    {
        var id = NewId();
        var body = Body(id).Replace("\"amount\"", "\"currencyCode\":\"USD\",\"amount\"", StringComparison.Ordinal);

        using var response = await PostAsync(body);

        var (payment, _, _) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(payment!.CurrencyCode, Is.EqualTo("ZAR"));
        }
    }

    [Test, Property("Req", "REQ-26")]
    public async Task Post_NewPayment_StoresTheWholeRecord()
    {
        var id = NewId();

        using var response = await PostAsync(Body(id));

        var payment = (await LoadAsync(id)).Payment!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.CustomerId, Is.EqualTo(CustomerId));
            Assert.That(payment.StoredCardId, Is.EqualTo(CardId));
            Assert.That(payment.SubMerchantId, Is.EqualTo(SubMerchantId));
            Assert.That(payment.Amount, Is.EqualTo(1999));
            Assert.That(payment.CurrencyCode, Is.EqualTo("ZAR"));
            Assert.That(payment.TransactionId, Is.Not.Empty);
            Assert.That(payment.OrderNumber, Is.Not.Empty);
            Assert.That(payment.RequestHash, Has.Length.EqualTo(64));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.Pending));
            Assert.That(payment.CreatedAt, Is.EqualTo(Now));
            Assert.That(payment.UpdatedAt, Is.EqualTo(Now));
            Assert.That(payment.ExpiresAt, Is.EqualTo(Now.AddSeconds(60)));
        }
    }

    [Test, Property("Req", "REQ-SETUP")]
    public async Task OpenApi_PostPayments_HasResponseExamples()
    {
        // OpenAPI is served in every environment.
        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));
        var responses = (await JsonAsync(response))["paths"]!["/payments"]!["post"]!["responses"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(responses["202"]!["content"]!["application/json"]!["example"], Is.Not.Null);
            Assert.That(responses["200"]!["content"]!["application/json"]!["example"], Is.Not.Null);
            Assert.That(responses["409"]!["content"]!["application/problem+json"]!["example"], Is.Not.Null);
            Assert.That(responses["422"]!["content"]!["application/problem+json"]!["example"], Is.Not.Null);
        }
    }

    private static string NewId() => $"app-{Guid.CreateVersion7():N}";

    private static StoredCard Card(Guid id, string customerId, bool isActive) => new()
    {
        Id = id,
        CustomerId = customerId,
        Token = "tok_approve",
        Email = "test@example.com",
        IsActive = isActive,
        CreatedAt = Now,
    };

    private static string Body(
        string appPaymentId,
        long amount = 1999,
        string customerId = CustomerId,
        string subMerchantId = SubMerchantId) =>
        JsonSerializer.Serialize(new { appPaymentId, customerId, subMerchantId, amount });

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

    private static async Task<JsonNode> JsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    private async Task<HttpResponseMessage> PostAsync(string body)
    {
        using var content = Json(body);
        return await client.PostAsync(new Uri("/payments", UriKind.Relative), content);
    }

    private async Task<(Payment? Payment, List<PaymentEvent> Events, List<OutboxMessage> Outbox)> LoadAsync(string id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = Db(scope);
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.AppPaymentId == id);
        var paymentId = payment?.Id ?? Guid.Empty;
        return (
            payment,
            await db.PaymentEvents.AsNoTracking().Where(e => e.PaymentId == paymentId).ToListAsync(),
            await db.OutboxMessages.AsNoTracking().Where(m => m.PaymentId == paymentId).ToListAsync());
    }
}
