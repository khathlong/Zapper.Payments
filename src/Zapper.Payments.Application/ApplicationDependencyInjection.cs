using Microsoft.Extensions.DependencyInjection;

namespace Zapper.Payments.Application;

public static class ApplicationDependencyInjection
{
    /// <summary>Registers what Application owns: validation of its request models.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Called here, not in a host: the validation source generator only sees this assembly's types.
        services.AddValidation();
        return services;
    }
}
