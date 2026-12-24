using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Zapper.Payments.IntegrationTests.Acme;

/// <summary>Stands in for the network: answers each attempt as the test says and records what was sent.</summary>
internal sealed class FakeAcmeHandler : HttpMessageHandler
{
    private readonly ConcurrentQueue<SentRequest> sent = new();
    private int attempts;

    /// <summary>Called with the attempt number, starting at 1.</summary>
    public Func<int, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
        (_, _) => Task.FromResult(Reply(HttpStatusCode.OK, "00"));

    public IReadOnlyList<SentRequest> Sent => [.. sent];

    public static HttpResponseMessage Reply(
        HttpStatusCode status,
        string code,
        string transactionStatus = "Success",
        string? transactionId = null,
        int? retryAfterSeconds = null,
        long? authAmount = null)
    {
        var body = JsonSerializer.Serialize(new
        {
            MessageHeader = new { MessageID = "acme-message-1", MessageDateTime = "2026-12-21T12:00:00.000", Channel = "App" },
            PaymentResponse = new
            {
                TransactionID = transactionId,
                TransactionDateTime = "2026-12-21T12:00:00.000",
                ReconID = "MR1",
                AuthCode = "123456",
                TransactionStatus = transactionStatus,
                AuthAmount = authAmount,
                ResponseDetail = new { Source = "Acquirer", Code = code, Description = "d", ClientMessage = "m" },
            },
        });
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (retryAfterSeconds is { } seconds)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        }

        return response;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        sent.Enqueue(new SentRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            body,
            TimeProvider.System.GetTimestamp()));
        return await Respond(Interlocked.Increment(ref attempts), cancellationToken);
    }
}
