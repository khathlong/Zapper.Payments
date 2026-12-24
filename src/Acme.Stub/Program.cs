using System.Threading.RateLimiting;
using Acme.Stub.Endpoints;
using Acme.Stub.Helpers;
using Acme.Stub.Interfaces;
using Acme.Stub.Options;
using Acme.Stub.Services;

if (args is ["--health-check"])
{
    return await HealthProbeHelper.CheckAsync();
}

var builder = WebApplication.CreateBuilder(args);

if (string.Equals(builder.Configuration["LOG_FORMAT"], "json", StringComparison.OrdinalIgnoreCase))
{
    builder.Logging.ClearProviders().AddJsonConsole();
}

builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.Services.AddSingleton(StubSettings.From(builder.Configuration));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ITransactionStoreService, TransactionStoreService>();
builder.Services.AddSingleton<IStatusEventStoreService, StatusEventStoreService>();
builder.Services.AddSingleton<IWebhookSenderService, WebhookSenderService>();
builder.Services.AddHttpClient();

// Acme's account limit: 20 requests per second.
builder.Services.AddSingleton<RateLimiter>(_ => new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
{
    PermitLimit = 20,
    Window = TimeSpan.FromSeconds(1),
    QueueLimit = 0,
}));

var app = builder.Build();

app.MapGet("/health", () => Results.Ok());
app.MapAcmeEndpoints();
app.MapControlEndpoints();

await app.RunAsync();
return 0;
