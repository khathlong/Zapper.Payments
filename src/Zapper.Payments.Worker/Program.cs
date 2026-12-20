using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zapper.Payments.Infrastructure.Acme;
using Zapper.Payments.Infrastructure.Configuration;
using Zapper.Payments.Infrastructure.Messaging;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Persistence;

if (args is ["--health-check"])
{
    return ContainerHealthProbe.CheckHeartbeat();
}

var builder = Host.CreateApplicationBuilder(args);

builder.AddObservability("zapper-payments-worker");

// Longer than one Acme attempt, shorter than compose's 60 s stop_grace_period.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(45));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddWorkerOptions(builder.Configuration);
builder.Services.AddSubmissionOptions(builder.Configuration);
builder.Services.AddPaymentsDatabase(builder.Configuration.GetRequired(EnvironmentVariables.PaymentsDbConnection));
builder.Services.AddAcmeClient(builder.Configuration);

builder.Services.AddHostedService<OutboxRelay>();
builder.Services.AddHostedService<InboxProcessor>();
builder.Services.AddHostedService<Reconciler>();
builder.Services.AddHostedService<HeartbeatService>();

await builder.Build().RunAsync();
return 0;
