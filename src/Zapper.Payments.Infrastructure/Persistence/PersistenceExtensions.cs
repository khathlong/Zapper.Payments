using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zapper.Payments.Application.Persistence;

namespace Zapper.Payments.Infrastructure.Persistence;

public static class PersistenceExtensions
{
    public static IServiceCollection AddPaymentsDatabase(this IServiceCollection services, string connectionString) =>
        services.AddDbContext<PaymentsDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly("Zapper.Payments.Infrastructure")
                .EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention());
}
