using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Zapper.Payments.Application.Persistence;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.IntegrationTests;

[TestFixture]
public sealed class MigrationTests
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    [OneTimeSetUp]
    public Task StartAsync() => postgres.StartAsync();

    [OneTimeTearDown]
    public async Task StopAsync() => await postgres.DisposeAsync();

    [Test, Property("Req", "REQ-SETUP")]
    public async Task Migrations_apply_and_match_the_model()
    {
        await using var services = new ServiceCollection()
            .AddPaymentsDatabase(postgres.GetConnectionString())
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

        await db.Database.MigrateAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(db.Database.HasPendingModelChanges(), Is.False);
            Assert.That(await db.Database.GetPendingMigrationsAsync(), Is.Empty);
            Assert.That(await db.Payments.CountAsync(), Is.Zero);
        }
    }
}
