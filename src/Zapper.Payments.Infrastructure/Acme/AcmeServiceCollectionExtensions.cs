using System.Net;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Timeout;
using Zapper.Payments.Application.Payments;
using Zapper.Payments.Infrastructure.Configuration;

namespace Zapper.Payments.Infrastructure.Acme;

public static class AcmeServiceCollectionExtensions
{
    public static IServiceCollection AddAcmeClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAcmeClientOptions(configuration);

        var client = services
            .AddHttpClient<IAcmeClient, AcmeClient>((provider, http) =>
            {
                var options = provider.GetRequiredService<IOptions<AcmeClientOptions>>().Value;
                http.BaseAddress = options.BaseUrl;
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                // The per-attempt timeout below governs; HttpClient's own 100 s cap would cut retries short.
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            // Acme closes idle connections at 60 s, so drop them first.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(50),
            })
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        client.AddResilienceHandler("acme", (pipeline, context) =>
        {
            var options = context.ServiceProvider.GetRequiredService<IOptions<AcmeClientOptions>>().Value;
            var rps = options.MaxRequestsPerSecond;

            // Outermost first. The rate limiter sits inside retry so that every attempt spends budget.
            pipeline.AddConcurrencyLimiter(permitLimit: rps * 2, queueLimit: rps * 5);

            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromSeconds(1),
                ShouldRetryAfterHeader = true,
                // 429 and 5xx only. A timeout is never retried: the outcome is unknown, so query instead.
                // The retried request is the same message, so it keeps the same TransactionID.
                ShouldHandle = args => ValueTask.FromResult(args.Outcome.Result is { } response
                    && (response.StatusCode == HttpStatusCode.TooManyRequests || IsServerError(response))),
            });

            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                SamplingDuration = TimeSpan.FromSeconds(Math.Max(60, options.RequestTimeoutSeconds * 2)),
                ShouldHandle = args => ValueTask.FromResult(
                    args.Outcome.Exception is HttpRequestException or TimeoutRejectedException
                    || (args.Outcome.Result is { } response && IsServerError(response))),
            });

            // One token at a time keeps any one-second window at or about the account limit.
            var limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
            {
                TokenLimit = 1,
                TokensPerPeriod = 1,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1d / rps),
                QueueLimit = rps * 5,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true,
            });
            pipeline.AddRateLimiter(limiter);

            pipeline.AddTimeout(TimeSpan.FromSeconds(options.RequestTimeoutSeconds));

            context.OnPipelineDisposed(limiter.Dispose);
        });

        return services;
    }

    private static bool IsServerError(HttpResponseMessage response) => (int)response.StatusCode >= 500;
}
