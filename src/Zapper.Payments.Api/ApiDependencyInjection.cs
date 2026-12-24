using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using Zapper.Payments.Api.DependencyInjection;
using Zapper.Payments.Api.Endpoints;
using Zapper.Payments.Api.Handlers;
using Zapper.Payments.Api.Interfaces.Security;
using Zapper.Payments.Api.Options;
using Zapper.Payments.Api.Services.Security;
using Zapper.Payments.Infrastructure.Constants;

namespace Zapper.Payments.Api;

public static class ApiDependencyInjection
{
    /// <summary>Registers the HTTP concerns: webhook authentication, error handling and API documentation.</summary>
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WebhookOptions>()
            .Bind(configuration)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IBasicAuthVerifierService, BasicAuthVerifierService>();
        services.AddSingleton<IHmacSignatureVerifierService, HmacSignatureVerifierService>();

        services.AddApiProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddOpenApi();
        return services;
    }

    public static WebApplication MapApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.MapOpenApi();
        app.MapScalarApiReference(options => options
            .WithTitle("Zapper Payments API")
            .WithTheme(ScalarTheme.BluePlanet)
            .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient));

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(HealthConstants.ReadyTag),
        });

        app.MapPaymentEndpoints();
        app.MapWebhookEndpoints();
        app.MapReportEndpoints();
        return app;
    }
}
