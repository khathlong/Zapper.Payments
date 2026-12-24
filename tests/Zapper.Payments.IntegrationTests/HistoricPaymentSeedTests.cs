using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;
using Zapper.Payments.Application.Interfaces.Seeding;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Migrator;

namespace Zapper.Payments.IntegrationTests;

[TestFixture]
public sealed class HistoricPaymentSeedTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    private static readonly string[] SeededCustomers =
    [
        "cust-approve=tok_approve",
        "cust-decline=tok_decline_51",
        "cust-do-not-honour=tok_decline_05",
        "cust-retryable=tok_retryable_91",
        "cust-duplicate-advice=tok_duplicate_advice",
        "cust-partial=tok_partial_auth",
        "cust-advice-first=tok_advice_first",
    ];

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private IHost host = null!;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        await postgres.StartAsync();

        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["PAYMENTS_DB_CONNECTION"] = postgres.GetConnectionString();
        builder.AddInfrastructure("integration-tests");
        builder.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        host = builder.Build();

        await MigrateAndSeedAsync();
        await MigrateAndSeedAsync();
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        host?.Dispose();
        await postgres.DisposeAsync();
    }

    [Test, Property("Req", "REQ-09")]
    public async Task Migrator_RunTwice_SeedsEverythingExactlyOnce()
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope);

        var customers = await db.StoredCards.Select(c => c.CustomerId + "=" + c.Token).ToListAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await db.SubMerchants.CountAsync(), Is.EqualTo(3));
            Assert.That(customers, Is.EquivalentTo(SeededCustomers));
            Assert.That(await db.Payments.CountAsync(), Is.EqualTo(6));
            Assert.That(await db.PaymentEvents.CountAsync(), Is.EqualTo(20));
            Assert.That(await db.OutboxMessages.CountAsync(), Is.Zero);
        }
    }

    [TestCase("seed-001", "ZAP0004182", PaymentStatus.Approved, 1999L, 1999L, 0L, 0L)]
    [TestCase("seed-002", "ZAP0004182", PaymentStatus.Declined, 2500L, null, 0L, 0L)]
    [TestCase("seed-003", "ZAP0004182", PaymentStatus.PartiallyRefunded, 5000L, 5000L, 1500L, 0L)]
    [TestCase("seed-004", "ZAP0004183", PaymentStatus.Reversed, 2500L, 2500L, 0L, 2500L)]
    [TestCase("seed-005", "ZAP0004183", PaymentStatus.Approved, 3000L, 3000L, 0L, 0L)]
    [TestCase("seed-006", "ZAP0004184", PaymentStatus.Approved, 2000L, 1000L, 0L, 0L)]
    [Property("Req", "REQ-09")]
    public async Task Migrator_HistoricPayment_HasTheExpectedProjection(
        string appPaymentId,
        string subMerchantId,
        PaymentStatus status,
        long amount,
        long? authorised,
        long refunded,
        long reversed)
    {
        await using var scope = host.Services.CreateAsyncScope();

        var payment = await Db(scope).Payments.SingleAsync(p => p.AppPaymentId == appPaymentId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(payment.SubMerchantId, Is.EqualTo(subMerchantId));
            Assert.That(payment.Status, Is.EqualTo(status));
            Assert.That(payment.Amount, Is.EqualTo(amount));
            Assert.That(payment.AuthorisedAmount, Is.EqualTo(authorised));
            Assert.That(payment.RefundedAmount, Is.EqualTo(refunded));
            Assert.That(payment.ReversedAmount, Is.EqualTo(reversed));
            Assert.That(payment.RequiresAttention, Is.False);
            Assert.That(payment.NextReconcileAt, Is.Null);
            Assert.That(payment.OrderNumber, Does.Match("^ZP[0-9]{10}$"));
        }
    }

    [Test, Property("Req", "REQ-09")]
    public async Task Migrator_HistoricEvents_AreDated20DecemberSast()
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope);

        var times = await db.PaymentEvents.Select(e => e.OccurredAt).ToListAsync();
        var late = await db.Payments.SingleAsync(p => p.AppPaymentId == "seed-005");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                times.Select(t => t.ToOffset(TimeSpan.FromHours(2)).Date).Distinct(),
                Is.EqualTo(new[] { new DateTime(2026, 12, 20) }));
            Assert.That(late.OutcomeAt, Is.EqualTo(new DateTimeOffset(2026, 12, 20, 21, 30, 0, TimeSpan.Zero)));
        }
    }

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

    private async Task MigrateAndSeedAsync()
    {
        await using var scope = host.Services.CreateAsyncScope();
        await MigratorRun.ExecuteAsync(
            Db(scope),
            scope.ServiceProvider.GetRequiredService<IHistoricPaymentSeederService>(),
            scope.ServiceProvider.GetRequiredService<TimeProvider>(),
            NullLogger.Instance,
            CancellationToken.None);
    }
}
