using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.DependencyInjection;

internal static class PersistenceDependencyInjection
{
    public static IServiceCollection AddPaymentsDatabase(this IServiceCollection services, string connectionString) =>
        services.AddDbContext<PaymentsDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention());
}
