using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zapper.Payments.Application;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Application.Models.Payments;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure;
using Zapper.Payments.Infrastructure.Helpers.Persistence;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Infrastructure.Services.Payments;
using Zapper.Payments.Worker;
using Zapper.Payments.IntegrationTests.Stub;

namespace Zapper.Payments.IntegrationTests.Dispatch;

/// <summary>The services as the Worker registers them, over a real database, with helpers to age rows.</summary>
internal sealed class DispatchHost : IDisposable
{
    public const string SubMerchantId = "ZAP0004182";

    /// <summary>Each token is also the ID of the customer who holds it.</summary>
    private static readonly string[] Tokens = ["tok_approve", "tok_decline_51", "tok_partial_auth", "tok_advice_first", "tok_duplicate_advice"];

    private readonly IHost host;

    public DispatchHost(
        string connectionString,
        Uri? baseUrl = null,
        Action<IHostApplicationBuilder>? configure = null,
        int attemptTimeoutSeconds = 2,
        bool runWorker = false)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["PAYMENTS_DB_CONNECTION"] = connectionString;
        builder.Configuration["ACME_BASE_URL"] = (baseUrl ?? new Uri("http://acme.test")).ToString();
        builder.Configuration["ACME_API_KEY"] = AcmeStubHost.ApiKey;
        builder.Configuration["ACME_MERCHANT_ID"] = AcmeStubHost.MerchantId;
        builder.Configuration["ACME_REQUEST_TIMEOUT_SECONDS"] =
            attemptTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        builder.Configuration["FACILITATOR_NAME"] = "ZAP";
        builder.Configuration["ACQUIRER"] = "FNB";
        builder.Services.AddApplication();
        builder.AddInfrastructure("integration-tests", withAcmeClient: true);
        if (runWorker)
        {
            builder.Services.AddWorker(builder.Configuration);
        }

        configure?.Invoke(builder);
        host = builder.Build();
    }

    public IServiceProvider Services => host.Services;

    public Task StartAsync() => host.StartAsync();

    public Task StopAsync() => host.StopAsync();

    public void Dispose() => host.Dispose();

    public async Task ResetAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = Db(scope);
        await db.Database.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE inbox_messages, outbox_messages, payment_events, acme_interactions, payments, stored_cards, sub_merchants CASCADE");
        var now = TimeProvider.System.GetUtcNow();
        db.SubMerchants.Add(new SubMerchant
        {
            Id = SubMerchantId,
            TradingName = "Cafe del Sol",
            City = "Cape Town",
            Region = "WC",
            Country = "ZA",
            MerchantCategoryCode = "5812",
            CreatedAt = now,
        });
        foreach (var token in Tokens)
        {
            db.StoredCards.Add(new StoredCard
            {
                Id = Guid.CreateVersion7(),
                CustomerId = token,
                Token = token,
                Email = "test@example.com",
                IsActive = true,
                CreatedAt = now,
            });
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Accepts a payment as the Api does and returns its ID.</summary>
    public async Task<Guid> SubmitAsync(long amount = 1999, string token = "tok_approve")
    {
        var appPaymentId = Guid.NewGuid().ToString("N");
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPaymentSubmissionService>().SubmitAsync(
            new SubmitPaymentRequest(appPaymentId, token, SubMerchantId, amount),
            CancellationToken.None);
        return await Db(scope).Payments.Where(p => p.AppPaymentId == appPaymentId).Select(p => p.Id).SingleAsync();
    }

    public Task<DispatchBatchResult> DispatchAsync(CancellationToken cancellationToken = default) =>
        Services.GetRequiredService<IOutboxDispatcherService>()
            .DispatchBatchAsync(20, TimeSpan.FromSeconds(90), cancellationToken);

    public Task<ReconcileBatchResult> ReconcileAsync() =>
        Services.GetRequiredService<IPaymentReconcilerService>().ReconcileBatchAsync(5, CancellationToken.None);

    public async Task<Payment> PaymentAsync(Guid id)
    {
        await using var scope = Services.CreateAsyncScope();
        return await Db(scope).Payments.AsNoTracking().SingleAsync(p => p.Id == id);
    }

    public async Task<OutboxMessage> OutboxAsync(Guid paymentId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await Db(scope).OutboxMessages.AsNoTracking().SingleAsync(m => m.PaymentId == paymentId);
    }

    public async Task<List<string>> EventKeysAsync(Guid paymentId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await Db(scope).PaymentEvents
            .Where(e => e.PaymentId == paymentId)
            .Select(e => e.SourceEventKey)
            .ToListAsync();
    }

    public async Task<List<AcmeInteraction>> AuditAsync(Guid paymentId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await Db(scope).AcmeInteractions.AsNoTracking().Where(x => x.PaymentId == paymentId).ToListAsync();
    }

    /// <summary>Stands in for time passing before the next claim: the row is due and unlocked.</summary>
    public Task MakeDueAsync(Guid paymentId) => ExecuteAsync(
        $"UPDATE outbox_messages SET available_at = now() - interval '1 second', locked_until = NULL WHERE payment_id = {paymentId}");

    public async Task ExpireAsync(Guid paymentId)
    {
        await ExecuteAsync($"UPDATE payments SET expires_at = now() - interval '1 second' WHERE id = {paymentId}");
        await ExecuteAsync(
            $"UPDATE outbox_messages SET expires_at = now() - interval '1 second' WHERE payment_id = {paymentId}");
        await MakeDueAsync(paymentId);
    }

    /// <summary>Makes the payment due for a query, as if <paramref name="sinceSend"/> had passed since it was sent.</summary>
    public async Task AgeAsync(Guid paymentId, TimeSpan sinceSend)
    {
        var sentAt = TimeProvider.System.GetUtcNow() - sinceSend;
        await ExecuteAsync($"""
            UPDATE payments SET last_sent_at = {sentAt},
                next_reconcile_at = CASE WHEN next_reconcile_at IS NULL THEN NULL ELSE now() - interval '1 second' END
            WHERE id = {paymentId}
            """);
        await ExecuteAsync(
            $"UPDATE outbox_messages SET first_sent_at = {sentAt} WHERE payment_id = {paymentId} AND first_sent_at IS NOT NULL");
    }

    /// <summary>Stands in for the inbox processor (spec 03): an approving Payment Advice.</summary>
    public async Task ApproveByAdviceAsync(Guid paymentId)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = Db(scope);
        var updater = scope.ServiceProvider.GetRequiredService<IPaymentProjectionUpdaterService>();
        await ConcurrencyRetryHelper.ExecuteAsync(
            db,
            async ct =>
            {
                var payment = await db.Payments.SingleAsync(p => p.Id == paymentId, ct);
                await updater.ApplyAsync(
                    payment,
                    [
                        new PaymentEvent
                        {
                            EventType = PaymentEventType.Approved,
                            Source = PaymentEventSource.PaymentAdvice,
                            SourceEventKey = "advice:test",
                            ResponseCode = "00",
                            Amount = payment.Amount,
                            OccurredAt = TimeProvider.System.GetUtcNow(),
                        },
                    ],
                    ct);
                await db.SaveChangesAsync(ct);
            },
            CancellationToken.None);
    }

    public async Task ExecuteAsync(FormattableString sql)
    {
        await using var scope = Services.CreateAsyncScope();
        await Db(scope).Database.ExecuteSqlAsync(sql);
    }

    private static PaymentsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
}
