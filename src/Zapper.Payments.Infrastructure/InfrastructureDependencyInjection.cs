using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zapper.Payments.Application.Interfaces.Notifications;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Application.Interfaces.Reporting;
using Zapper.Payments.Application.Interfaces.Seeding;
using Zapper.Payments.Infrastructure.Constants;
using Zapper.Payments.Infrastructure.DependencyInjection;
using Zapper.Payments.Infrastructure.Helpers.Configuration;
using Zapper.Payments.Infrastructure.Interfaces.Payments;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Infrastructure.Services.Notifications;
using Zapper.Payments.Infrastructure.Services.Payments;
using Zapper.Payments.Infrastructure.Services.Reporting;
using Zapper.Payments.Infrastructure.Services.Seeding;

namespace Zapper.Payments.Infrastructure;

public static class InfrastructureDependencyInjection
{
    /// <summary>
    /// Registers everything Infrastructure owns: observability, clock, database and its health check.
    /// Only the Worker asks for the Acme client, so no other host needs the Acme API key.
    /// </summary>
    public static TBuilder AddInfrastructure<TBuilder>(
        this TBuilder builder,
        string serviceName,
        bool withAcmeClient = false)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddObservability(serviceName);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSubmissionOptions(builder.Configuration);
        builder.Services.AddPaymentsDatabase(
            builder.Configuration.GetRequired(ConfigurationConstants.PaymentsDbConnection));

        builder.Services.AddScoped<IPaymentProjectionUpdaterService, PaymentProjectionUpdaterService>();
        builder.Services.AddScoped<IPaymentSubmissionService, PaymentSubmissionService>();
        builder.Services.AddScoped<IPaymentQueryService, PaymentQueryService>();
        builder.Services.AddScoped<IHistoricPaymentSeederService, HistoricPaymentSeederService>();
        builder.Services.AddScoped<IWebhookInboxService, WebhookInboxService>();
        builder.Services.AddScoped<IDailySummaryService, DailySummaryService>();

        // Database only: Acme is never part of a health check.
        builder.Services.AddHealthChecks().AddDbContextCheck<PaymentsDbContext>(tags: [HealthConstants.ReadyTag]);

        if (withAcmeClient)
        {
            builder.Services.AddAcmeClient(builder.Configuration);
            // They need the Acme settings, so only the host that calls Acme can resolve them.
            builder.Services.AddSingleton<IOutboxDispatcherService, OutboxDispatcherService>();
            builder.Services.AddSingleton<IPaymentReconcilerService, PaymentReconcilerService>();
            builder.Services.AddSingleton<IInboxProcessorService, InboxProcessorService>();
        }

        return builder;
    }
}
