using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Zapper.Payments.IntegrationTests.Stub;

/// <summary>Stands in for our webhook endpoints: records every notification and answers 200.</summary>
internal sealed class FakeWebhookReceiver : IAsyncDisposable
{
    public const string AdvicePath = "/advice";
    public const string StatusPath = "/status";

    private readonly ConcurrentQueue<ReceivedWebhook> received = new();
    private readonly WebApplication app;

    private FakeWebhookReceiver(WebApplication app) => this.app = app;

    public IReadOnlyCollection<ReceivedWebhook> Advices => [.. received.Where(w => w.Path == AdvicePath)];

    public IReadOnlyCollection<ReceivedWebhook> Statuses => [.. received.Where(w => w.Path == StatusPath)];

    public Uri Url(string path) => new(new Uri(app.Urls.First()), path);

    public static async Task<FakeWebhookReceiver> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var receiver = new FakeWebhookReceiver(app);
        app.MapPost(AdvicePath, receiver.RecordAsync);
        app.MapPost(StatusPath, receiver.RecordAsync);
        await app.StartAsync();
        return receiver;
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();

    private async Task RecordAsync(HttpContext context)
    {
        using var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body, context.RequestAborted);
        received.Enqueue(new ReceivedWebhook(
            context.Request.Path,
            context.Request.Headers.Authorization,
            context.Request.Headers["x-signature"],
            body.ToArray()));
    }
}
