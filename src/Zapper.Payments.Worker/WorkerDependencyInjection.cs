using Zapper.Payments.Worker.Options;
using Zapper.Payments.Worker.Workers;

namespace Zapper.Payments.Worker;

public static class WorkerDependencyInjection
{
    public static IServiceCollection AddWorker(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WorkerOptions>()
            .Bind(configuration)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Longer than one Acme attempt, shorter than compose's 60 s stop_grace_period.
        // Stopped together, so that every loop stops claiming at once.
        services.Configure<HostOptions>(options =>
        {
            options.ShutdownTimeout = TimeSpan.FromSeconds(45);
            options.ServicesStopConcurrently = true;
        });

        services.AddHostedService<OutboxDispatchWorker>();
        services.AddHostedService<InboxProcessingWorker>();
        services.AddHostedService<ReconciliationWorker>();
        services.AddHostedService<HeartbeatService>();
        return services;
    }
}
