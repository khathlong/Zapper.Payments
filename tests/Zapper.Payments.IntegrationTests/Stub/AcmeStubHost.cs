using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Acme.Stub;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Zapper.Payments.IntegrationTests.Stub;

/// <summary>A fresh stub and receiver: stored transactions and the rate limit never leak between tests.</summary>
internal sealed class AcmeStubHost : IAsyncDisposable
{
    public const string ApiKey = "sk_test_stub";
    public const string MerchantId = "8B67BF88-BB8D-4EB5-ADFC-0F5C97C7ED67";
    public const string WebhookSecret = "stub-test-secret";
    public const string AdviceUsername = "acme-advice";
    public const string AdvicePassword = "stub-test-password";

    /// <summary>Longer than <see cref="ClientTimeout"/>, so a hang always times out.</summary>
    public static readonly TimeSpan Hang = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(2);

    private readonly WebApplicationFactory<AcmeStubEntryPoint> factory;

    private AcmeStubHost(FakeWebhookReceiver receiver, Uri? webhookBase)
    {
        Receiver = receiver;
        factory = new WebApplicationFactory<AcmeStubEntryPoint>().WithWebHostBuilder(web =>
        {
            web.UseSetting("ACME_API_KEY", ApiKey);
            web.UseSetting("ACME_MERCHANT_ID", MerchantId);
            web.UseSetting("ACME_ADVICE_USERNAME", AdviceUsername);
            web.UseSetting("ACME_ADVICE_PASSWORD", AdvicePassword);
            web.UseSetting("ACME_WEBHOOK_SECRET", WebhookSecret);
            web.UseSetting("ACME_STUB_ADVICE_URL", WebhookUrl(receiver, webhookBase, FakeWebhookReceiver.AdvicePath, "/webhooks/acme/advice"));
            web.UseSetting("ACME_STUB_STATUS_URL", WebhookUrl(receiver, webhookBase, FakeWebhookReceiver.StatusPath, "/webhooks/acme/transaction-status"));
            web.UseSetting("ACME_STUB_HANG_SECONDS", "5");
            web.UseSetting("ACME_STUB_ADVICE_DELAY_MS", "50");
            web.UseUrls("http://127.0.0.1:0");
        });
        // A real socket: the in-memory test server would hold a client's timeout until the handler finished.
        factory.UseKestrel(0);
        Client = factory.CreateClient();
    }

    public FakeWebhookReceiver Receiver { get; }

    public HttpClient Client { get; }

    public static async Task<AcmeStubHost> StartAsync(Uri? webhookBase = null) =>
        new(await FakeWebhookReceiver.StartAsync(), webhookBase);

    /// <summary>A valid payment request; the ID and order number are new unless given.</summary>
    public static JsonObject Payment(
        string token = "tok_approve",
        long amount = 1999,
        string? transactionId = null,
        string? orderNumber = null) => new()
        {
            ["MerchantID"] = MerchantId,
            ["TransactionID"] = transactionId ?? Guid.CreateVersion7().ToString(),
            ["OrderNumber"] = orderNumber ?? "T" + Guid.NewGuid().ToString("N")[..11],
            ["Amount"] = amount,
            ["CurrencyCode"] = "ZAR",
            ["PaymentService"] = "CardNotPresent",
            ["Card"] = new JsonObject { ["Token"] = token },
            ["CardOnFileScenario"] = "CIT",
            ["SubMerchantID"] = "ZAP0004182",
            ["MerchantCategoryCode"] = "5812",
            ["CardAcceptorName"] = "ZAP*CAFE DEL SOL".PadRight(40),
        };

    public async Task<HttpResponseMessage> SubmitAsync(
        JsonObject payment, string apiKey = ApiKey, CancellationToken cancellationToken = default)
    {
        var envelope = new JsonObject
        {
            ["MessageHeader"] = new JsonObject
            {
                ["MessageDateTime"] = "2026-12-21T10:00:00.000",
                ["MessageID"] = Guid.NewGuid().ToString(),
                ["Channel"] = "App",
            },
            ["PaymentRequest"] = payment.DeepClone(),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/payment")
        {
            Content = new StringContent(envelope.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return await Client.SendAsync(request, cancellationToken);
    }

    /// <summary>True when no response came within <see cref="ClientTimeout"/>, well inside the hang.</summary>
    public async Task<bool> TimesOutAsync(JsonObject payment)
    {
        using var timeout = new CancellationTokenSource(ClientTimeout);
        var started = TimeProvider.System.GetTimestamp();
        try
        {
            using var response = await SubmitAsync(payment, cancellationToken: timeout.Token);
            return false;
        }
        catch (OperationCanceledException)
        {
            return TimeProvider.System.GetElapsedTime(started) < Hang;
        }
    }

    public async Task<HttpResponseMessage> QueryAsync(string transactionId)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"/apirttq/query/Merchant/{MerchantId}?TransactionID={transactionId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
        return await Client.SendAsync(request);
    }

    public async Task<JsonNode> RecordAsync(string transactionId) =>
        (await Client.GetFromJsonAsync<JsonNode>(new Uri($"/_stub/transactions/{transactionId}", UriKind.Relative)))!;

    public async Task<JsonNode> TriggerStatusAsync(object body)
    {
        using var response = await Client.PostAsJsonAsync("/_stub/transaction-status", body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    }

    public static async Task<JsonNode> JsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>(JsonSerializerOptions.Default))!;

    /// <summary>Advice is sent in the background.</summary>
    public async Task<IReadOnlyCollection<ReceivedWebhook>> AdvicesAsync(int expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (Receiver.Advices.Count < expected)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }

        // Long enough for an unwanted extra delivery to show up.
        await Task.Delay(TimeSpan.FromMilliseconds(300), timeout.Token);
        return Receiver.Advices;
    }

    // Notifications go to our Api when its address is given, else to the fake receiver.
    private static string WebhookUrl(FakeWebhookReceiver receiver, Uri? webhookBase, string fakePath, string path) =>
        (webhookBase is null ? receiver.Url(fakePath) : new Uri(webhookBase, path)).ToString();

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await factory.DisposeAsync();
        await Receiver.DisposeAsync();
    }
}
