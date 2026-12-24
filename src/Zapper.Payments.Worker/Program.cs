using Zapper.Payments.Application;
using Zapper.Payments.Infrastructure;
using Zapper.Payments.Worker;
using Zapper.Payments.Worker.Helpers;

if (args is ["--health-check"])
{
    return WorkerHeartbeatHelper.Check();
}

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddApplication();
builder.AddInfrastructure("zapper-payments-worker", withAcmeClient: true);
builder.Services.AddWorker(builder.Configuration);

await builder.Build().RunAsync();
return 0;
