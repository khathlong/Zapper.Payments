using Testcontainers.PostgreSql;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.IntegrationTests.Stub;

namespace Zapper.Payments.IntegrationTests.Acme;

/// <summary>Spec 02: the client against the Acme stub.</summary>
[TestFixture]
public sealed class AcmeClientStubTests
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private AcmeStubHost stub = null!;
    private AcmeClientHost host = null!;

    [OneTimeSetUp]
    public async Task StartDatabaseAsync()
    {
        await postgres.StartAsync();
        using var migrator = new AcmeClientHost(postgres.GetConnectionString());
        await migrator.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task StopDatabaseAsync() => await postgres.DisposeAsync();

    [SetUp]
    public async Task StartAsync()
    {
        stub = await AcmeStubHost.StartAsync();
        host = new AcmeClientHost(
            postgres.GetConnectionString(),
            baseUrl: stub.Client.BaseAddress,
            attemptTimeoutSeconds: (int)AcmeStubHost.ClientTimeout.TotalSeconds);
    }

    [TearDown]
    public async Task StopAsync()
    {
        host.Dispose();
        await stub.DisposeAsync();
    }

    [Test, Property("Req", "REQ-13")]
    public async Task SubmitThenQuery_ApproveToken_IsApprovedBothWays()
    {
        var payment = AcmeClientHost.NewPayment();

        var submitted = await host.SubmitAsync(payment);
        var queried = await host.QueryAsync(payment);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(submitted.Value, Is.TypeOf<Approved>());
            Assert.That(((Approved)submitted.Value!).AuthorisedAmount, Is.EqualTo(1999));
            Assert.That(queried.Value, Is.TypeOf<Approved>());
        }
    }

    [Test, Property("Req", "ACME-06")]
    public async Task Submit_DeclineToken_IsDeclined()
    {
        var outcome = await host.SubmitAsync(AcmeClientHost.NewPayment(), "tok_decline_51");

        Assert.That(((Declined)outcome.Value!).ResponseCode, Is.EqualTo("51"));
    }

    [Test, Property("Req", "REQ-24")]
    public async Task Submit_HangTrigger_IsUnknownThenResolvedByQuery()
    {
        var payment = AcmeClientHost.NewPayment(17777);

        var submitted = await host.SubmitAsync(payment);
        await Task.Delay(AcmeStubHost.Hang);
        var queried = await host.QueryAsync(payment);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(submitted.Value, Is.EqualTo(new Unknown("timeout")));
            Assert.That(queried.Value, Is.TypeOf<Approved>());
        }
    }

    [TestCase(4290, typeof(Approved))]
    [TestCase(4291, typeof(NotSent))]
    [TestCase(4292, typeof(NotSent))]
    [Property("Req", "ACME-10")]
    public async Task Submit_RateLimitTrigger_MapsToItsOutcome(long amount, Type expected)
    {
        var outcome = await host.SubmitAsync(AcmeClientHost.NewPayment(amount));

        Assert.That(outcome.Value, Is.TypeOf(expected));
    }
}
