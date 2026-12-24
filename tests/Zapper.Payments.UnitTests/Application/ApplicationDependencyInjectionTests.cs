using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Validation;
using Zapper.Payments.Application;
using Zapper.Payments.Application.Models.Payments;

namespace Zapper.Payments.UnitTests.Application;

[TestFixture]
public sealed class ApplicationDependencyInjectionTests
{
    [Test, Property("Req", "REQ-SETUP")]
    public void Registers_validation_for_the_request_models()
    {
        using var services = new ServiceCollection().AddApplication().BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<ValidationOptions>>().Value;

        Assert.That(options.TryGetValidatableTypeInfo(typeof(SubmitPaymentRequest), out _), Is.True);
    }
}
