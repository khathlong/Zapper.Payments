using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zapper.Payments.Application.Interfaces.Seeding;
using Zapper.Payments.Infrastructure;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Migrator;

var builder = Host.CreateApplicationBuilder(args);
builder.AddInfrastructure("zapper-payments-migrator");

using var host = builder.Build();
using var scope = host.Services.CreateScope();

var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
var historicPayments = scope.ServiceProvider.GetRequiredService<IHistoricPaymentSeederService>();
var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();

try
{
    await MigratorRun.ExecuteAsync(db, historicPayments, timeProvider, logger, CancellationToken.None);
    return 0;
}
#pragma warning disable CA1031 // Any failure must give a non-zero exit so that compose stops dependants.
catch (Exception exception)
#pragma warning restore CA1031
{
    MigratorRun.LogFailed(logger, exception);
    return 1;
}
