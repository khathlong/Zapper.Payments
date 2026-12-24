using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Acme.Stub.Contracts.Webhooks;
using Acme.Stub.Helpers;
using Acme.Stub.Interfaces;
using Acme.Stub.Options;

namespace Acme.Stub.Services;

/// <summary>Delivers notifications and, like Acme, resends three times when the answer is not 200.</summary>
public sealed partial class WebhookSenderService(
    IHttpClientFactory httpClientFactory,
    StubSettings settings,
    TimeProvider timeProvider,
    ILogger<WebhookSenderService> logger) : IWebhookSenderService
{
    private const int Resends = 3;
    private static readonly TimeSpan ResendDelay = TimeSpan.FromSeconds(2);

    public Task<bool> SendAdviceAsync(
        PaymentAdviceRequest advice, Action onPost, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(advice, AcmeWireHelper.PascalCase);
        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{settings.AdviceUsername}:{settings.AdvicePassword}"));

        return DeliverAsync(
            settings.AdviceUrl,
            body,
            request => request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials),
            onPost,
            cancellationToken);
    }

    public Task<bool> SendStatusAsync(TransactionStatusRequest status, CancellationToken cancellationToken)
    {
        // Sign exactly the bytes that are sent.
        var body = JsonSerializer.SerializeToUtf8Bytes(status, AcmeWireHelper.CamelCase);
        var signature = Convert.ToBase64String(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(settings.WebhookSecret), body));

        return DeliverAsync(
            settings.StatusUrl,
            body,
            request => request.Headers.Add("x-signature", signature),
            onPost: null,
            cancellationToken);
    }

    private async Task<bool> DeliverAsync(
        Uri url,
        byte[] body,
        Action<HttpRequestMessage> authenticate,
        Action? onPost,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt <= Resends; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(ResendDelay, timeProvider, cancellationToken);
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) };
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                authenticate(request);

                using var client = httpClientFactory.CreateClient();
                onPost?.Invoke();
                using var response = await client.SendAsync(request, cancellationToken);
                LogDelivery(logger, url.AbsolutePath, (int)response.StatusCode, attempt + 1);

                if (response.StatusCode == System.Net.HttpStatusCode.OK)
                {
                    return true;
                }
            }
            // A cancellation we did not ask for is the client's own timeout.
            catch (Exception exception) when (exception is HttpRequestException
                || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                LogUnreachable(logger, url.AbsolutePath, attempt + 1, exception.Message);
            }
        }

        return false;
    }

    [LoggerMessage(LogLevel.Information, "Webhook {Path} answered {Status} (attempt {Attempt})")]
    private static partial void LogDelivery(ILogger logger, string path, int status, int attempt);

    [LoggerMessage(LogLevel.Warning, "Webhook {Path} unreachable (attempt {Attempt}): {Reason}")]
    private static partial void LogUnreachable(ILogger logger, string path, int attempt, string reason);
}
