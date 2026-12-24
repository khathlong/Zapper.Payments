using ArchUnitNET.NUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Zapper.Payments.ArchitectureTests;

[TestFixture]
public sealed class LayerTests
{
    private const string Contracts = @"^Zapper\.Payments\.Infrastructure\.Models\.Acme\.Contracts";
    private const string Acme = @"^Zapper\.Payments\.Infrastructure\.(\w+\.)?Acme(\.|$)";

    private static IEnumerable<string> References(System.Reflection.Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(x => x.Name!);

    [Test, Property("Req", "REQ-SETUP")]
    public void Domain_depends_on_nothing_outside_the_base_class_library() =>
        Assert.That(
            References(Solution.Domain).Where(name =>
                !name.StartsWith("System.", StringComparison.Ordinal) && name != "netstandard"),
            Is.Empty);

    [Test, Property("Req", "REQ-SETUP")]
    public void Application_does_not_depend_on_infrastructure_persistence_or_AspNetCore() =>
        Assert.That(
            References(Solution.Application).Where(name =>
                name.StartsWith("Npgsql", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
                || name == "Zapper.Payments.Infrastructure"),
            Is.Empty);

    [Test, Property("Req", "REQ-SETUP")]
    public void The_stub_shares_no_code_with_the_service() =>
        Assert.That(
            References(Solution.Stub).Where(name => name.StartsWith("Zapper", StringComparison.Ordinal)),
            Is.Empty);

    [Test, Property("Req", "REQ-SETUP")]
    public void Only_the_Acme_namespace_uses_Acme_contracts()
    {
        var contracts = Types().That().ResideInNamespaceMatching(Contracts);
        Assert.That(contracts.GetObjects(Solution.Architecture), Is.Not.Empty);

        Types().That().DoNotResideInNamespaceMatching(Acme)
            .Should().NotDependOnAny(contracts)
            .Check(Solution.Architecture);
    }

    [Test, Property("Req", "REQ-SETUP")]
    public void Api_does_not_reference_the_Acme_client()
    {
        var client = Classes().That().HaveFullName("Zapper.Payments.Infrastructure.Services.Acme.AcmeClientService");
        Assert.That(client.GetObjects(Solution.Architecture), Is.Not.Empty);

        Types().That().ResideInAssembly(Solution.Api)
            .Should().NotDependOnAny(client)
            .Check(Solution.Architecture);
    }

    [Test, Property("Req", "REQ-SETUP")]
    public void Api_and_Worker_do_not_touch_the_database_directly()
    {
        var context = Classes().That().HaveFullName("Zapper.Payments.Infrastructure.Persistence.PaymentsDbContext");
        Assert.That(context.GetObjects(Solution.Architecture), Is.Not.Empty);

        Types().That().ResideInAssembly(Solution.Api, Solution.Worker)
            .Should().NotDependOnAny(context)
            .Check(Solution.Architecture);
    }
}
