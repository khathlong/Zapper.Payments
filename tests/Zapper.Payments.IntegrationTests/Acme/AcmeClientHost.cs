using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.IntegrationTests.Acme;

/// <summary>The Acme client as the Worker registers it, over a real database and a chosen network.</summary>
internal sealed class AcmeClientHost : IDisposable
{
    public const string ApiKey = "sk_test_stub";
    public const string MerchantId = "8B67BF88-BB8D-4EB5-ADFC-0F5C97C7ED67";

    private readonly IHost host;

    public AcmeClientHost(
        string connectionString,
        FakeAcmeHandler? handler = null,
        TimeProvider? timeProvider = null,
        Uri? baseUrl = null,
        int attemptTimeoutSeconds = 35)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["PAYMENTS_DB_CONNECTION"] = connectionString;
        builder.Configuration["ACME_BASE_URL"] = (baseUrl ?? new Uri("http://acme.test")).ToString();
        builder.Configuration["ACME_API_KEY"] = ApiKey;
        builder.Configuration["ACME_MERCHANT_ID"] = MerchantId;
        builder.Configuration["ACME_REQUEST_TIMEOUT_SECONDS"] =
            attemptTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        builder.Configuration["FACILITATOR_NAME"] = "ZAP";
        builder.Configuration["ACQUIRER"] = "FNB";
        builder.AddInfrastructure("integration-tests", withAcmeClient: true);
        if (timeProvider is not null)
        {
            builder.Services.AddSingleton(timeProvider);
        }

        if (handler is not null)
        {
            builder.Services.AddHttpClient(nameof(IAcmeClientService)).ConfigurePrimaryHttpMessageHandler(() => handler);
        }

        host = builder.Build();
    }

    public IServiceProvider Services => host.Services;

    public static Payment NewPayment(long amount = 1999, DateTimeOffset? expiresAt = null)
    {
        var id = Guid.CreateVersion7();
        return new Payment
        {
            Id = id,
            AppPaymentId = id.ToString("N"),
            TransactionId = Guid.CreateVersion7().ToString(),
            OrderNumber = "T" + Guid.NewGuid().ToString("N")[..11],
            Amount = amount,
            CurrencyCode = "ZAR",
            ExpiresAt = expiresAt ?? TimeProvider.System.GetUtcNow().AddMinutes(5),
        };
    }

    public static StoredCard Card(string token = "tok_approve") =>
        new() { Token = token, Email = "approve@example.com" };

    public static SubMerchant Merchant() => new()
    {
        Id = "ZAP0004182",
        TradingName = "Cafe del Sol",
        City = "Cape Town",
        Region = "WC",
        Country = "ZA",
        MerchantCategoryCode = "5812",
    };

    public async Task<GatewayOutcome> SubmitAsync(Payment payment, string token = "tok_approve")
    {
        await using var scope = host.Services.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<IAcmeClientService>();
        return await client.SubmitPaymentAsync(payment, Card(token), Merchant(), CancellationToken.None);
    }

    public async Task<GatewayOutcome> QueryAsync(Payment payment)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var client = scope.ServiceProvider.GetRequiredService<IAcmeClientService>();
        return await client.QueryTransactionAsync(payment, CancellationToken.None);
    }

    public async Task<List<AcmeInteraction>> AuditAsync(Guid paymentId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        return await db.AcmeInteractions.Where(x => x.PaymentId == paymentId).ToListAsync();
    }

    public async Task MigrateAsync()
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Database.MigrateAsync();
    }

    public void Dispose() => host.Dispose();
}
