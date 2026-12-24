using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Zapper.Payments.Infrastructure.Options;

namespace Zapper.Payments.Infrastructure.DependencyInjection;

/// <summary>Binds the environment variables that Infrastructure owns.</summary>
internal static class ConfigurationDependencyInjection
{
    public static IServiceCollection AddAcmeClientOptions(this IServiceCollection services, IConfiguration configuration) =>
        services.AddValidated<AcmeClientOptions>(configuration);

    public static IServiceCollection AddSubmissionOptions(this IServiceCollection services, IConfiguration configuration) =>
        services.AddValidated<SubmissionOptions>(configuration);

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
