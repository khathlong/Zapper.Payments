using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Testcontainers.PostgreSql;
using Zapper.Payments.Api.Handlers;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Infrastructure.Services.Payments;

namespace Zapper.Payments.IntegrationTests.Reporting;

/// <summary>Each test reports on its own day, so they share one database without interfering.</summary>
[TestFixture]
public sealed class DailySummaryTests
{
    private const string Cafe = "ZAP0004182";
    private const string Books = "ZAP0005000";
    private static readonly Guid CardId = Guid.Parse("01900000-0000-7000-8000-0000000000c1");
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 14, 2, 11, 120, TimeSpan.Zero);

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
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
            web.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now)));
        });
        client = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = Db(scope);
        await db.Database.MigrateAsync();
        db.SubMerchants.Add(SubMerchant(Cafe, "Cafe del Sol"));
        db.SubMerchants.Add(SubMerchant(Books, "Book Nook"));
        db.StoredCards.Add(new StoredCard
        {
            Id = CardId,
            CustomerId = "cust-001",
            Token = "tok_approve",
            Email = "test@example.com",
            IsActive = true,
            CreatedAt = Now,
        });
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

    [Test, Property("Req", "REQ-30")]
    public async Task Get_EveryKindOfOutcomeForTwoSubMerchants_GivesCountsAndValuesPerSubMerchant()
    {
        var at = Noon(1);
        await CreateAsync(Cafe, 1000, at, Approval(1000, at));
        await CreateAsync(Cafe, 700, at, Decline(at));
        await CreateAsync(Cafe, 500, at, Approval(500, at), Reversal(500, at));
        await CreateAsync(Cafe, 900, at, Approval(900, at), Refund(300, at));
        await CreateAsync(Books, 2500, at, Approval(2500, at));

        var response = await SummaryAsync(1);
        var lines = response["lines"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response["date"]!.ToString(), Is.EqualTo(Day(1)));
            Assert.That(response["timeZone"]!.ToString(), Is.EqualTo("SAST (UTC+02:00)"));
            Assert.That(response["generatedAt"]!.GetValue<DateTimeOffset>(), Is.EqualTo(Now));
            Assert.That(lines.Select(l => l!["subMerchantId"]!.ToString()), Is.EqualTo(new[] { Cafe, Books }));
            AssertLine(lines[0]!, approved: (3, 2400), declined: (1, 700), reversals: (1, 500), refunds: (1, 300));
            AssertLine(lines[1]!, approved: (1, 2500));
            Assert.That(lines[0]!["tradingName"]!.ToString(), Is.EqualTo("Cafe del Sol"));
            Assert.That(lines[0]!["currencyCode"]!.ToString(), Is.EqualTo("ZAR"));
        }
    }

    [Test, Property("Req", "DEC-10")]
    public async Task Get_ApprovalsEitherSideOfSastMidnight_CountOnTheSastDay()
    {
        // 23:30 SAST on the day, then 00:00 SAST the next day.
        var late = Noon(3).AddHours(11.5);
        var midnight = Noon(3).AddHours(12);
        await CreateAsync(Cafe, 100, late, Approval(100, late));
        await CreateAsync(Cafe, 200, midnight, Approval(200, midnight));

        var day = await LinesAsync(3);
        var next = await LinesAsync(4);

        using (Assert.EnterMultipleScope())
        {
            AssertLine(day.Single()!, approved: (1, 100));
            AssertLine(next.Single()!, approved: (1, 200));
        }
    }

    [Test, Property("Req", "DEC-10"), Property("Req", "ACME-16")]
    public async Task Get_RefundTwoDaysAfterApproval_CountsOnTheRefundDayOnly()
    {
        await CreateAsync(Cafe, 1000, Noon(6), Approval(1000, Noon(6)), Refund(400, Noon(8)));

        var approvalDay = await LinesAsync(6);
        var refundDay = await LinesAsync(8);

        using (Assert.EnterMultipleScope())
        {
            AssertLine(approvalDay.Single()!, approved: (1, 1000));
            AssertLine(refundDay.Single()!, refunds: (1, 400));
        }
    }

    [Test, Property("Req", "ACME-16")]
    public async Task Get_TwoPartialRefunds_CountsBothAndSumsThem()
    {
        var at = Noon(10);
        await CreateAsync(Cafe, 1000, at, Approval(1000, at), Refund(100, at), Refund(250, at));

        var lines = await LinesAsync(10);

        AssertLine(lines.Single()!, approved: (1, 1000), refunds: (2, 350));
    }

    [Test, Property("Req", "ACME-17")]
    public async Task Get_PartialAuthorisation_ContributesTheAuthorisedAmount()
    {
        var at = Noon(12);
        await CreateAsync(Cafe, 1999, at, Advice(1999, at), Approval(1000, at));

        var lines = await LinesAsync(12);

        AssertLine(lines.Single()!, approved: (1, 1000));
    }

    [Test, Property("Req", "REQ-16")]
    public async Task Get_DuplicateAdvice_CountsTheApprovalOnce()
    {
        var at = Noon(14);
        var id = await CreateAsync(Cafe, 1999, at, Approval(1999, at), Advice(1999, at));
        var duplicate = Advice(1999, at);
        duplicate.SourceEventKey = EventKeyHelper.PaymentAdvice("second-delivery");
        await ApplyAsync(id, duplicate);

        var lines = await LinesAsync(14);

        AssertLine(lines.Single()!, approved: (1, 1999));
    }

    [Test, Property("Req", "REQ-30")]
    public async Task Get_FailedAndUnknownPayments_ShowOnlyUnknownAsUnresolved()
    {
        var at = Noon(16);
        await CreateAsync(Books, 300, at, Failure(at));
        await CreateAsync(Cafe, 400, at, Unresolved(at));
        await CreateAsync(Cafe, 500, at);

        var lines = await LinesAsync(16);

        AssertLine(lines.Single()!, unresolved: 2);
    }

    [Test, Property("Req", "REQ-31")]
    public async Task Get_AndTheSqlFileInPsql_ReturnIdenticalFigures()
    {
        var at = Noon(18);
        await CreateAsync(Cafe, 1000, at, Approval(800, at), Refund(100, at), Reversal(800, at));
        await CreateAsync(Cafe, 700, at, Decline(at));
        await CreateAsync(Books, 2500, at, Approval(2500, at));
        await CreateAsync(Books, 400, at, Unresolved(at));

        var fromApi = (await LinesAsync(18)).Select(line => string.Join(',', Columns.Select(c => line![c]!.ToString())));
        var fromPsql = await RunSqlFileAsync(Day(18));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fromApi.Count(), Is.EqualTo(2));
            Assert.That(fromPsql, Is.EqualTo(fromApi));
        }
    }

    [TestCase("")]
    [TestCase("?date=")]
    [TestCase("?date=2026-13-01")]
    [TestCase("?date=20-12-2026")]
    [TestCase("?date=yesterday")]
    [Property("Req", "REQ-31")]
    public async Task Get_MissingOrMalformedDate_IsABadRequest(string query)
    {
        using var response = await client.GetAsync(new Uri($"/reports/daily-summary{query}", UriKind.Relative));
        var problem = (await response.Content.ReadFromJsonAsync<JsonNode>())!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem["errors"]!["date"], Is.Not.Null);
        }
    }

    [TestCase("2099-01-01")]
    [TestCase("0001-01-01")]
    [TestCase("9999-12-31")]
    [Property("Req", "REQ-31")]
    public async Task Get_DayWithoutActivity_HasNoLines(string date)
    {
        using var response = await client.GetAsync(new Uri($"/reports/daily-summary?date={date}", UriKind.Relative));
        var body = (await response.Content.ReadFromJsonAsync<JsonNode>())!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body["lines"]!.AsArray(), Is.Empty);
        }
    }

    [Test, Property("Req", "REQ-30")]
    public async Task Get_TwoCurrencies_GivesALineForEach()
    {
        var at = Noon(20);
        await CreateAsync(Cafe, 1000, at, Approval(1000, at));
        var other = await CreateAsync(Cafe, 500, at, Approval(500, at));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await Db(scope).Payments
                .Where(p => p.Id == other)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.CurrencyCode, "USD"));
        }

        var lines = await LinesAsync(20);

        Assert.That(
            lines.Select(l => (l!["currencyCode"]!.ToString(), l["approvedValue"]!.GetValue<long>())),
            Is.EqualTo(new[] { ("USD", 500L), ("ZAR", 1000L) }));
    }

    [Test, Property("Req", "REQ-30")]
    public async Task Get_RefundOnADeclinedOrUnknownPayment_ChangesNoColumn()
    {
        var at = Noon(22);
        await CreateAsync(Cafe, 1000, at, Decline(at), Refund(1000, at), Reversal(1000, at));
        await CreateAsync(Books, 800, at, Unresolved(at), Refund(800, at));

        var lines = await LinesAsync(22);

        using (Assert.EnterMultipleScope())
        {
            // The declined payment is flagged for the refund, so it needs attention.
            AssertLine(lines[0]!, declined: (1, 1000), attention: 1);
            AssertLine(lines[1]!, unresolved: 1);
        }
    }

    [Test, Property("Req", "REQ-30")]
    public async Task Get_ReversalAndRefundOnOnePayment_CountsBothAndOneAttention()
    {
        var at = Noon(24);
        await CreateAsync(Cafe, 1000, at, Approval(1000, at), Refund(200, at), Reversal(1000, at));

        var lines = await LinesAsync(24);

        AssertLine(lines.Single()!, approved: (1, 1000), reversals: (1, 1000), refunds: (1, 200), attention: 1);
    }

    [Test, Property("Req", "DEC-15")]
    public async Task Get_ApprovalWithoutAnAuthorisedAmount_IsUnresolvedUntilConfirmed()
    {
        var at = Noon(26);
        var id = await CreateAsync(Cafe, 1999, at, Advice(1999, at), Refund(100, at));

        var before = await LinesAsync(26);
        var query = Event(PaymentEventType.Approved, PaymentEventSource.Reconciler, EventKeyHelper.Reconciler("00"), at);
        query.AuthorisedAmount = 1500;
        await ApplyAsync(id, query);
        var after = await LinesAsync(26);

        using (Assert.EnterMultipleScope())
        {
            AssertLine(before.Single()!, unresolved: 1);
            AssertLine(after.Single()!, approved: (1, 1500), refunds: (1, 100));
        }
    }

    private static readonly string[] Columns =
    [
        "subMerchantId", "tradingName", "currencyCode", "approvedCount", "approvedValue", "declinedCount",
        "declinedValue", "reversalCount", "reversalValue", "refundCount", "refundValue", "netValue",
        "unresolvedCount", "attentionCount",
    ];

    private static void AssertLine(
        JsonNode line,
        (int Count, long Value) approved = default,
        (int Count, long Value) declined = default,
        (int Count, long Value) reversals = default,
        (int Count, long Value) refunds = default,
        int unresolved = 0,
        int attention = 0)
    {
        long Read(string name) => line[name]!.GetValue<long>();

        Assert.That(
            Columns.Skip(3).Select(Read),
            Is.EqualTo(new[]
            {
                approved.Count, approved.Value, declined.Count, declined.Value, reversals.Count, reversals.Value,
                refunds.Count, refunds.Value, approved.Value - reversals.Value - refunds.Value, unresolved, attention,
            }),
            string.Join(',', Columns.Skip(3)));
    }

    // 10:00 UTC, which is noon in SAST.
    private static DateTimeOffset Noon(int day) => new(2026, 11, day, 10, 0, 0, TimeSpan.Zero);

    private static string Day(int day) => Noon(day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static SubMerchant SubMerchant(string id, string tradingName) => new()
    {
        Id = id,
        TradingName = tradingName,
        City = "Cape Town",
        Region = "WC",
        Country = "ZA",
        MerchantCategoryCode = "5812",
        CreatedAt = Now,
    };

    private static PaymentEvent Event(
        PaymentEventType type, PaymentEventSource source, string key, DateTimeOffset at) =>
        new() { EventType = type, Source = source, SourceEventKey = key, OccurredAt = at };

    private static PaymentEvent Approval(long authorised, DateTimeOffset at)
    {
        var approval = Event(PaymentEventType.Approved, PaymentEventSource.SyncResponse, EventKeyHelper.SyncResponse(1), at);
        approval.AuthorisedAmount = authorised;
        return approval;
    }

    private static PaymentEvent Advice(long requested, DateTimeOffset at)
    {
        var advice = Event(
            PaymentEventType.Approved, PaymentEventSource.PaymentAdvice, EventKeyHelper.PaymentAdvice("first"), at);
        advice.Amount = requested;
        return advice;
    }

    private static PaymentEvent Decline(DateTimeOffset at) =>
        Event(PaymentEventType.Declined, PaymentEventSource.SyncResponse, EventKeyHelper.SyncResponse(1), at);

    private static PaymentEvent Unresolved(DateTimeOffset at) =>
        Event(PaymentEventType.Unknown, PaymentEventSource.System, EventKeyHelper.Unknown("timeout", 1), at);

    private static PaymentEvent Failure(DateTimeOffset at) =>
        Event(PaymentEventType.Failed, PaymentEventSource.System, EventKeyHelper.Failed("rejected"), at);

    private static PaymentEvent Refund(long amount, DateTimeOffset at) =>
        Adjustment(PaymentEventType.Refunded, amount, at);

    private static PaymentEvent Reversal(long amount, DateTimeOffset at) =>
        Adjustment(PaymentEventType.Reversed, amount, at);

    private static PaymentEvent Adjustment(PaymentEventType type, long amount, DateTimeOffset at)
    {
        var key = EventKeyHelper.TransactionStatus(Guid.CreateVersion7().ToString());
        var adjustment = Event(type, PaymentEventSource.TransactionStatus, key, at);
        adjustment.Amount = amount;
        return adjustment;
    }

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

    /// <summary>Stores a payment and projects it from its events, as the running service does.</summary>
    private async Task<Guid> CreateAsync(
        string subMerchantId, long amount, DateTimeOffset createdAt, params PaymentEvent[] events)
    {
        var id = Guid.CreateVersion7();
        var unique = id.ToString("N");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            db.Payments.Add(new Payment
            {
                Id = id,
                AppPaymentId = unique,
                RequestHash = new string('0', 64),
                CustomerId = "cust-001",
                SubMerchantId = subMerchantId,
                StoredCardId = CardId,
                Amount = amount,
                TransactionId = unique,
                OrderNumber = unique[^12..],
                ExpiresAt = createdAt.AddMinutes(1),
                CreatedAt = createdAt,
                UpdatedAt = createdAt,
            });
            await db.SaveChangesAsync();
        }

        await ApplyAsync(
            id, [Event(PaymentEventType.Created, PaymentEventSource.System, EventKeyHelper.Created(), createdAt), .. events]);
        return id;
    }

    private async Task ApplyAsync(Guid id, params PaymentEvent[] events)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = Db(scope);
        var updater = scope.ServiceProvider.GetRequiredService<IPaymentProjectionUpdaterService>();

        await ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                var payment = await db.Payments.SingleAsync(p => p.Id == id, ct);
                await updater.ApplyAsync(payment, events, ct);
                await db.SaveChangesAsync(ct);
            },
            CancellationToken.None);
    }

    private async Task<JsonNode> SummaryAsync(int day)
    {
        using var response = await client.GetAsync(new Uri($"/reports/daily-summary?date={Day(day)}", UriKind.Relative));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    }

    private async Task<JsonArray> LinesAsync(int day) => (await SummaryAsync(day))["lines"]!.AsArray();

    /// <summary>Runs docs/sql/daily-summary.sql as a reviewer would, under a session time zone far from SAST.</summary>
    private async Task<IEnumerable<string>> RunSqlFileAsync(string date)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Zapper.Payments.slnx")))
        {
            directory = directory.Parent!;
        }

        var sql = await File.ReadAllBytesAsync(Path.Combine(directory.FullName, "docs", "sql", "daily-summary.sql"));
        await postgres.CopyAsync(sql, "/tmp/daily-summary.sql");

        var connection = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString());
        var result = await postgres.ExecAsync(
        [
            "env", "PGTZ=America/New_York",
            "psql", "-U", connection.Username!, "-d", connection.Database!, "--csv", "-t",
            "-v", "ON_ERROR_STOP=1", "-v", $"report_date={date}", "-f", "/tmp/daily-summary.sql",
        ]);

        Assert.That(result.ExitCode, Is.Zero, result.Stderr);
        return result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
