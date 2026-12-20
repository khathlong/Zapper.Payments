using System.Reflection;
using System.Runtime.CompilerServices;

namespace Zapper.Payments.ArchitectureTests;

[TestFixture]
public sealed class ConventionTests
{
    private static IEnumerable<Type> AllTypes => Solution.All
        .SelectMany(assembly => assembly.GetTypes())
        .Where(type => !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false));

    [Test, Property("Req", "REQ-SETUP")]
    public void No_repository_unit_of_work_or_context_interface_exists() =>
        Assert.That(
            AllTypes.Where(type =>
                type.Name.EndsWith("Repository", StringComparison.Ordinal)
                || type.Name.EndsWith("UnitOfWork", StringComparison.Ordinal)
                || (type.IsInterface
                    && type.Name.StartsWith('I')
                    && type.Name.EndsWith("DbContext", StringComparison.Ordinal))),
            Is.Empty);

    [Test, Property("Req", "REQ-SETUP")]
    public void Entities_are_property_bags()
    {
        var entities = Solution.Domain.GetTypes()
            .Where(type => type.Namespace == "Zapper.Payments.Domain.Entities" && type.IsClass)
            .ToList();

        var methods = entities.SelectMany(type => type
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Select(method => $"{type.Name}.{method.Name}"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entities, Is.Not.Empty);
            Assert.That(methods, Is.Empty);
        }
    }

    [Test, Property("Req", "REQ-SETUP")]
    public void Request_and_response_types_are_records()
    {
        var models = AllTypes
            .Where(type => type.Name.EndsWith("Request", StringComparison.Ordinal)
                || type.Name.EndsWith("Response", StringComparison.Ordinal))
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(models, Is.Not.Empty);
            Assert.That(models.Where(type => type.GetMethod("<Clone>$") is null).Select(type => type.FullName), Is.Empty);
        }
    }
}
