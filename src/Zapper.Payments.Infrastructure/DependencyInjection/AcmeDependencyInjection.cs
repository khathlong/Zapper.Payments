using System.Net;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Timeout;
using Zapper.Payments.Application.Interfaces.Acme;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.Handlers.Acme;
using Zapper.Payments.Infrastructure.Interfaces.Acme;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Options;
using Zapper.Payments.Infrastructure.Services.Acme;

namespace Zapper.Payments.Infrastructure.DependencyInjection;

internal static partial class AcmeDependencyInjection
{
    private static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(AcmeConstants.TotalTimeoutSeconds);

    public static IServiceCollection AddAcmeClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAcmeClientOptions(configuration);
        services.AddSingleton<IAcquirerNameFormatService, FnbNameFormatService>();
        services.AddSingleton<ICardAcceptorNameFormatterService, CardAcceptorNameFormatterService>();
        services.AddSingleton<IAcmePaymentRequestBuilderService, AcmePaymentRequestBuilderService>();
        services.AddSingleton<IAcmeInteractionRecorderService, AcmeInteractionRecorderService>();
        services.AddTransient<AcmeAttemptHandler>();

        var client = services
            .AddHttpClient<IAcmeClientService, AcmeClientService>((provider, http) =>
            {
                var options = provider.GetRequiredService<IOptions<AcmeClientOptions>>().Value;
                http.BaseAddress = options.BaseUrl;
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                // The pipeline owns the timeouts.
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // Acme closes idle connections at 60 s, so drop them first.
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(50),
                // Well inside the attempt timeout, so "never connected" can be told from "no answer".
                ConnectTimeout = TimeSpan.FromSeconds(5),
            })
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        client.AddResilienceHandler("acme", ConfigurePipeline);
        // Added after the resilience handler, so it runs inside it, once per attempt.
        client.AddHttpMessageHandler<AcmeAttemptHandler>();

        return services;
    }

    private static void ConfigurePipeline(
        ResiliencePipelineBuilder<HttpResponseMessage> pipeline,
        ResilienceHandlerContext context)
    {
        var options = context.ServiceProvider.GetRequiredService<IOptions<AcmeClientOptions>>().Value;
        var timeProvider = context.ServiceProvider.GetRequiredService<TimeProvider>();
        var logger = context.ServiceProvider.GetRequiredService<ILogger<AcmeClientService>>();
        pipeline.TimeProvider = timeProvider;

        // Outermost first. The rate limiter sits inside retry so that every attempt spends budget.
        pipeline.AddTimeout(TotalTimeout);

        pipeline.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = AcmeConstants.MaxRetries,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            Delay = TimeSpan.FromSeconds(1),
            ShouldRetryAfterHeader = false,
            DelayGenerator = args => ValueTask.FromResult(
                args.Outcome.Result is { StatusCode: HttpStatusCode.TooManyRequests } limited
                    ? RetryAfter(limited, timeProvider)
                    : null),
            // 429 and 5xx only. A timeout is never retried: the outcome is unknown, so query instead.
            // The retried request is the same message, so it keeps the same TransactionID.
            ShouldHandle = args => ValueTask.FromResult(args.Outcome.Result is { } response
                && (IsServerError(response)
                    || (response.StatusCode == HttpStatusCode.TooManyRequests
                        && !(RetryAfter(response, timeProvider) > AcmeConstants.MaxRetryAfter)))),
        });

        pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 20,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromSeconds(15),
            ShouldHandle = args => ValueTask.FromResult(
                args.Outcome.Exception is TimeoutRejectedException
                || (args.Outcome.Result is { } response && IsServerError(response))),
            OnOpened = _ =>
            {
                Telemetry.AcmeCircuitState.Record(2);
                LogCircuitOpen(logger);
                return ValueTask.CompletedTask;
            },
            OnHalfOpened = _ =>
            {
                Telemetry.AcmeCircuitState.Record(1);
                return ValueTask.CompletedTask;
            },
            OnClosed = _ =>
            {
                Telemetry.AcmeCircuitState.Record(0);
                return ValueTask.CompletedTask;
            },
        });

        // One token at a time spreads requests evenly instead of allowing a burst.
        var limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = 1,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1d / options.MaxRequestsPerSecond),
            QueueLimit = AcmeConstants.RateQueueLimit,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });
        pipeline.AddRateLimiter(limiter);
        pipeline.AddConcurrencyLimiter(permitLimit: AcmeConstants.MaxConcurrentRequests, queueLimit: 0);
        pipeline.AddTimeout(TimeSpan.FromSeconds(options.RequestTimeoutSeconds));

        context.OnPipelineDisposed(limiter.Dispose);
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response, TimeProvider timeProvider) =>
        response.Headers.RetryAfter is { } header ? header.Delta ?? header.Date - timeProvider.GetUtcNow() : null;

    private static bool IsServerError(HttpResponseMessage response) => (int)response.StatusCode >= 500;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Acme circuit is open")]
    private static partial void LogCircuitOpen(ILogger logger);
}
