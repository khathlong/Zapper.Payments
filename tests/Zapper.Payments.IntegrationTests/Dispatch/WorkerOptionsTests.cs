using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Zapper.Payments.Application.Interfaces.Payments;
using Zapper.Payments.Infrastructure;
using Zapper.Payments.Worker;
using Zapper.Payments.Worker.Options;

namespace Zapper.Payments.IntegrationTests.Dispatch;

/// <summary>Start-up rules of spec 04; no database needed.</summary>
[TestFixture]
public sealed class WorkerOptionsTests
{
    [TestCase("74", false)]
    [TestCase("75", true)]
    [Property("Req", "ACME-07")]
    public void OutboxLease_MustOutlastTheLongestCall(string seconds, bool valid)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("OUTBOX_LEASE_SECONDS", seconds)])
            .Build();
        using var services = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();

        var options = services.GetRequiredService<IOptions<WorkerOptions>>();

        if (valid)
        {
            Assert.That(() => options.Value, Throws.Nothing);
        }
        else
        {
            Assert.That(() => options.Value, Throws.TypeOf<OptionsValidationException>());
        }
    }

    [Test, Property("Req", "REQ-06")]
    public void Dispatcher_IsNotRegisteredWithoutTheAcmeClient()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["PAYMENTS_DB_CONNECTION"] = "Host=localhost";
        builder.AddInfrastructure("integration-tests");

        Assert.That(
            builder.Services.Select(s => s.ServiceType),
            Has.No.Member(typeof(IOutboxDispatcherService)).And.No.Member(typeof(IPaymentReconcilerService)));
    }
}
