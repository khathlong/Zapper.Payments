using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zapper.Payments.Api.Handlers;
using Zapper.Payments.Application.Interfaces.Notifications;
using Zapper.Payments.Application.Models.Notifications;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.IntegrationTests.Stub;
using Zapper.Payments.IntegrationTests.Dispatch;

namespace Zapper.Payments.IntegrationTests.Webhooks;

/// <summary>The Api on a real socket, the Worker's services and the stub, which notifies that Api.</summary>
internal sealed class WebhookHost : IAsyncDisposable
{
    // The secret of the appendix's worked example. The stub signs with the "previous" one.
    public const string Secret = "k7Qf2mZr9XpL4vNcA8sTgH3wYbE6dJ5u";
    public const string CurrentPassword = "current-password";
    public const string AdvicePath = "/webhooks/acme/advice";
    public const string StatusPath = "/webhooks/acme/transaction-status";

    private readonly WebApplicationFactory<GlobalExceptionHandler> api;

    private WebhookHost(
        WebApplicationFactory<GlobalExceptionHandler> api, HttpClient client, AcmeStubHost stub, DispatchHost worker)
    {
        this.api = api;
        Client = client;
        Stub = stub;
        Worker = worker;
    }

    public HttpClient Client { get; }

    public AcmeStubHost Stub { get; }

    public DispatchHost Worker { get; }

    public static WebApplicationFactory<GlobalExceptionHandler> Api(string connectionString)
    {
        var api = new WebApplicationFactory<GlobalExceptionHandler>().WithWebHostBuilder(web =>
        {
            web.UseSetting("PAYMENTS_DB_CONNECTION", connectionString);
            web.UseSetting("ACME_MERCHANT_ID", AcmeStubHost.MerchantId);
            web.UseSetting("ACME_ADVICE_USERNAME", AcmeStubHost.AdviceUsername);
            web.UseSetting("ACME_ADVICE_PASSWORD", CurrentPassword);
            web.UseSetting("ACME_ADVICE_PASSWORD_PREVIOUS", AcmeStubHost.AdvicePassword);
            web.UseSetting("ACME_WEBHOOK_SECRET", Secret);
            web.UseSetting("ACME_WEBHOOK_SECRET_PREVIOUS", AcmeStubHost.WebhookSecret);
            web.UseSetting("PAYMENT_SUBMISSION_EXPIRY_SECONDS", "60");
            web.UseUrls("http://127.0.0.1:0");
        });
        // A real socket, so that the stub can reach it and Kestrel's body limit applies.
        api.UseKestrel(0);
        return api;
    }

    public static async Task<WebhookHost> StartAsync(string connectionString)
    {
        var api = Api(connectionString);
        var client = api.CreateClient();
        var stub = await AcmeStubHost.StartAsync(client.BaseAddress);
        var worker = new DispatchHost(connectionString, stub.Client.BaseAddress);
        await worker.ResetAsync();
        return new WebhookHost(api, client, stub, worker);
    }

    public static JsonObject Advice(Payment payment) => Advice(payment.TransactionId, payment.Amount);

    public static JsonObject Advice(string transactionId, long amount = 1999) => new()
    {
        ["RequestType"] = "Payment",
        ["MerchantID"] = AcmeStubHost.MerchantId,
        ["TransactionID"] = transactionId,
        ["TransactionDateTime"] = "2026-12-21T10:30:00.000",
        ["ReconID"] = "MR100000001",
        ["SystemsTraceAuditNumber"] = "42",
        ["Amount"] = amount,
        ["CurrencyCode"] = "ZAR",
        ["TransactionStatus"] = "Success",
        ["ResponseSource"] = "Acquirer",
        ["ResponseCode"] = "00",
        ["AuthCode"] = "123456",
    };

    public static JsonObject Status(Payment payment, long amount, string type = "Refund") => new()
    {
        ["transactionUUID"] = Guid.NewGuid().ToString(),
        ["transactionType"] = type,
        ["transactionDateTime"] = "2026-12-21T11:00:00.000",
        ["rrn"] = payment.OrderNumber,
        ["transactionAmount"] = amount,
        ["currencyCode"] = "ZAR",
        ["txResultCode"] = "00",
        ["isApproved"] = true,
    };

    public async Task<HttpResponseMessage> PostAdviceAsync(
        byte[] body, string? password = CurrentPassword, string username = AcmeStubHost.AdviceUsername)
    {
        using var request = Request(AdvicePath, body);
        if (password is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));
        }

        return await Client.SendAsync(request);
    }

    public Task<HttpResponseMessage> PostAdviceAsync(JsonObject advice) =>
        PostAdviceAsync(Encoding.UTF8.GetBytes(advice.ToJsonString()));

    public async Task<HttpResponseMessage> PostStatusAsync(byte[] body, string? signature)
    {
        using var request = Request(StatusPath, body);
        if (signature is not null)
        {
            request.Headers.Add("x-signature", signature);
        }

        return await Client.SendAsync(request);
    }

    public Task<HttpResponseMessage> PostStatusAsync(JsonObject status)
    {
        var body = Encoding.UTF8.GetBytes(status.ToJsonString());
        return PostStatusAsync(body, Sign(body, Secret));
    }

    public static string Sign(byte[] body, string secret) =>
        Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));

    public Task<InboxBatchResult> ProcessAsync() =>
        Worker.Services.GetRequiredService<IInboxProcessorService>().ProcessBatchAsync(20, CancellationToken.None);

    /// <summary>Submits and dispatches a payment.</summary>
    public async Task<Payment> SendAsync(long amount = 1999, string token = "tok_approve")
    {
        var id = await Worker.SubmitAsync(amount, token);
        await Worker.DispatchAsync();
        return await Worker.PaymentAsync(id);
    }

    public async Task<List<InboxMessage>> InboxAsync()
    {
        await using var scope = Worker.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>()
            .InboxMessages.AsNoTracking().OrderBy(m => m.ReceivedAt).ToListAsync();
    }

    /// <summary>Stub notifications are sent in the background.</summary>
    public async Task WaitForInboxAsync(int rows)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while ((await InboxAsync()).Count < rows)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
        }
    }

    public async Task<List<PaymentEvent>> EventsAsync(Guid paymentId)
    {
        await using var scope = Worker.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>()
            .PaymentEvents.AsNoTracking().Where(e => e.PaymentId == paymentId).ToListAsync();
    }

    public Task MakeInboxDueAsync() => Worker.ExecuteAsync(
        $"UPDATE inbox_messages SET available_at = now() - interval '1 second', locked_until = NULL");

    public async ValueTask DisposeAsync()
    {
        Worker.Dispose();
        await Stub.DisposeAsync();
        Client.Dispose();
        await api.DisposeAsync();
    }

    private static HttpRequestMessage Request(string path, byte[] body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return request;
    }
}
