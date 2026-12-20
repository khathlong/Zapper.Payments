using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Zapper.Payments.Infrastructure.Configuration;

/// <summary>The one place where environment variables are bound to options.</summary>
public static class ConfigurationExtensions
{
    public static IServiceCollection AddAcmeClientOptions(this IServiceCollection services, IConfiguration configuration) =>
        services.AddValidated<AcmeClientOptions>(configuration);

    public static IServiceCollection AddWebhookOptions(this IServiceCollection services, IConfiguration configuration) =>
        services.AddValidated<WebhookOptions>(configuration);

    public static IServiceCollection AddSubmissionOptions(this IServiceCollection services, IConfiguration configuration) =>
        services.AddValidated<SubmissionOptions>(configuration);

    public static IServiceCollection AddWorkerOptions(this IServiceCollection services, IConfiguration configuration) =>
        services.AddValidated<WorkerOptions>(configuration);

    private static IServiceCollection AddValidated<TOptions>(this IServiceCollection services, IConfiguration configuration)
        where TOptions : class
    {
        services.AddOptions<TOptions>()
            .Bind(configuration)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        return services;
    }
}
