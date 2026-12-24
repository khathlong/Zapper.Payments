using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;
using Zapper.Payments.Application.Exceptions.Common;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Infrastructure;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Infrastructure.Services.Payments;

namespace Zapper.Payments.IntegrationTests;

[TestFixture]
public sealed class PaymentProjectionUpdaterServiceTests
{
    private const string SubMerchantId = "ZAP0000001";
    private static readonly Guid CardId = Guid.Parse("01900000-0000-7000-8000-0000000000b1");
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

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

        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope);
        await db.Database.MigrateAsync();
        db.SubMerchants.Add(new SubMerchant
        {
            Id = SubMerchantId,
            TradingName = "Test",
            City = "Cape Town",
            Region = "WC",
            Country = "ZA",
            MerchantCategoryCode = "5812",
            CreatedAt = Now,
        });
        db.StoredCards.Add(new StoredCard
        {
            Id = CardId,
            CustomerId = "CUST",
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
        host?.Dispose();
        await postgres.DisposeAsync();
    }

    [Test, Property("Req", "REQ-27")]
    public async Task ApplyAsync_NewEvents_AreStoredWithSourceAndKeyAndProjected()
    {
        var id = await CreatePaymentAsync();

        await ApplyAsync(id, [Approval(1999)]);
        // The same key with a different amount: the stored event must not change.
        await ApplyAsync(id, [Approval(1000), Refund(500, $"{id}-r")]);

        var (payment, events) = await LoadAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                events.Select(e => (e.Source, e.SourceEventKey)),
                Is.EquivalentTo(new[]
                {
                    (PaymentEventSource.System, "created"),
                    (PaymentEventSource.SyncResponse, "sync:1"),
                    (PaymentEventSource.TransactionStatus, $"status:{id}-r"),
                }));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.PartiallyRefunded));
            Assert.That(payment.RefundedAmount, Is.EqualTo(500));
            Assert.That(payment.AuthorisedAmount, Is.EqualTo(1999));
            Assert.That(payment.UpdatedAt, Is.EqualTo(Now));
            Assert.That(payment.NextReconcileAt, Is.Null);
        }
    }

    [Test, Property("Req", "DEC-15")]
    public async Task ApplyAsync_ApprovalWithoutAmount_SchedulesAQuery()
    {
        var id = await CreatePaymentAsync();
        var advice = Event(PaymentEventType.Approved, PaymentEventSource.PaymentAdvice, EventKeyHelper.PaymentAdvice("a"));
        advice.Amount = 1999;

        await ApplyAsync(id, [advice]);

        var (payment, _) = await LoadAsync(id);
        Assert.That(payment.NextReconcileAt, Is.EqualTo(Now.AddSeconds(10)));
    }

    [Test, Property("Req", "REQ-15"), Property("Req", "REQ-16")]
    public async Task ExecuteAsync_TwoWritersWithDifferentEvents_BothSucceed()
    {
        var id = await CreatePaymentAsync();

        var attempts = await RaceAsync(id, Approval(1999), Refund(500, $"{id}-r"));

        var (payment, events) = await LoadAsync(id);
        var inbox = await InboxCountAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(attempts, Is.EqualTo(3), "the losing writer runs its whole delegate again");
            Assert.That(events, Has.Count.EqualTo(3));
            Assert.That(payment.Status, Is.EqualTo(PaymentStatus.PartiallyRefunded));
            Assert.That(inbox, Is.EqualTo(2), "each writer's own change is committed");
        }
    }

    [Test, Property("Req", "REQ-15"), Property("Req", "REQ-16")]
    public async Task ExecuteAsync_TwoWritersWithTheSameEvent_LeaveOneEventAndNoError()
    {
        var id = await CreatePaymentAsync();

        await RaceAsync(id, Approval(1999), Approval(1999));

        var (_, events) = await LoadAsync(id);
        var inbox = await InboxCountAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(events, Has.Count.EqualTo(2));
            Assert.That(inbox, Is.EqualTo(2));
        }
    }

    [Test, Property("Req", "REQ-16")]
    public async Task ExecuteAsync_ConflictOnEveryAttempt_ThrowsAfterThreeAndCommitsNothing()
    {
        var id = await CreatePaymentAsync();
        var attempts = 0;
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                attempts++;
                var payment = await db.Payments.SingleAsync(p => p.Id == id, ct);
                await BumpVersionAsync(id, ct);
                db.InboxMessages.Add(Inbox(id));
                payment.UpdatedAt = Now.AddSeconds(attempts);
                await db.SaveChangesAsync(ct);
            },
            CancellationToken.None));

        var inbox = await InboxCountAsync(id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(attempts, Is.EqualTo(ConcurrencyConstants.MaxAttempts));
            Assert.That(inbox, Is.Zero);
        }
    }

    [Test, Property("Req", "REQ-16")]
    public async Task ExecuteAsync_OtherUniqueViolation_IsNotRetried()
    {
        var id = await CreatePaymentAsync();
        var attempts = 0;
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope);

        await Assert.ThrowsAsync<DbUpdateException>(() => ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                attempts++;
                var copy = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == id, ct);
                copy.Id = Guid.CreateVersion7();
                db.Payments.Add(copy);
                await db.SaveChangesAsync(ct);
            },
            CancellationToken.None));

        Assert.That(attempts, Is.EqualTo(1));
    }

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

    private static PaymentEvent Event(PaymentEventType type, PaymentEventSource source, string key) =>
        new() { EventType = type, Source = source, SourceEventKey = key, OccurredAt = Now };

    private static PaymentEvent Approval(long authorised)
    {
        var approval = Event(PaymentEventType.Approved, PaymentEventSource.SyncResponse, EventKeyHelper.SyncResponse(1));
        approval.ResponseCode = "00";
        approval.AuthorisedAmount = authorised;
        return approval;
    }

    private static PaymentEvent Refund(long amount, string uuid)
    {
        var refund = Event(
            PaymentEventType.Refunded, PaymentEventSource.TransactionStatus, EventKeyHelper.TransactionStatus(uuid));
        refund.Amount = amount;
        return refund;
    }

    // Stands in for a caller's own change, such as marking an inbox row processed.
    private static InboxMessage Inbox(Guid paymentId) => new()
    {
        Id = Guid.CreateVersion7(),
        Source = InboxSource.PaymentAdvice,
        DedupeKey = $"{paymentId}:{Guid.CreateVersion7()}",
        RawBody = "{}",
        ReceivedAt = Now,
    };

    private async Task<int> InboxCountAsync(Guid paymentId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var prefix = paymentId.ToString();
        return await Db(scope).InboxMessages.CountAsync(m => m.DedupeKey.StartsWith(prefix));
    }

    private async Task<Guid> CreatePaymentAsync()
    {
        var id = Guid.CreateVersion7();
        var unique = id.ToString("N");
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope);
        var updater = scope.ServiceProvider.GetRequiredService<IPaymentProjectionUpdaterService>();

        await ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                var payment = new Payment
                {
                    Id = id,
                    AppPaymentId = unique,
                    RequestHash = new string('0', 64),
                    CustomerId = "CUST",
                    SubMerchantId = SubMerchantId,
                    StoredCardId = CardId,
                    Amount = 1999,
                    TransactionId = unique,
                    OrderNumber = unique[^12..],
                    ExpiresAt = Now.AddMinutes(1),
                    CreatedAt = Now,
                };
                db.Payments.Add(payment);
                await updater.ApplyAsync(
                    payment,
                    [Event(PaymentEventType.Created, PaymentEventSource.System, EventKeyHelper.Created())],
                    ct);
                await db.SaveChangesAsync(ct);
            },
            CancellationToken.None);

        return id;
    }

    private async Task ApplyAsync(Guid id, PaymentEvent[] events)
    {
        await using var scope = host.Services.CreateAsyncScope();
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

    /// <summary>Holds both writers until each has read the payment, then lets them save.</summary>
    private async Task<int> RaceAsync(Guid id, PaymentEvent first, PaymentEvent second)
    {
        var attempts = 0;
        var loaded = 0;
        var bothLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task WriteAsync(PaymentEvent newEvent)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = Db(scope);
            var updater = scope.ServiceProvider.GetRequiredService<IPaymentProjectionUpdaterService>();

            await ConcurrencyRetryHelper.ExecuteAsync(
                db,
                async ct =>
                {
                    Interlocked.Increment(ref attempts);
                    var payment = await db.Payments.SingleAsync(p => p.Id == id, ct);
                    db.InboxMessages.Add(Inbox(id));
                    await updater.ApplyAsync(payment, [newEvent], ct);
                    if (Interlocked.Increment(ref loaded) == 2)
                    {
                        bothLoaded.SetResult();
                    }

                    await bothLoaded.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
                    await db.SaveChangesAsync(ct);
                },
                CancellationToken.None);
        }

        await Task.WhenAll(WriteAsync(first), WriteAsync(second));
        return attempts;
    }

    private async Task BumpVersionAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await Db(scope).Payments
            .Where(p => p.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, Now), cancellationToken);
    }

    private async Task<(Payment Payment, List<PaymentEvent> Events)> LoadAsync(Guid id)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope);
        return (
            await db.Payments.AsNoTracking().SingleAsync(p => p.Id == id),
            await db.PaymentEvents.AsNoTracking().Where(e => e.PaymentId == id).ToListAsync());
    }
}
