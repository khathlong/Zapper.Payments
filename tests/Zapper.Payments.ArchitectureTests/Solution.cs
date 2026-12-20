using ArchUnitNET.Loader;
using Zapper.Payments.Application.Persistence;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Infrastructure.Acme;
using Assembly = System.Reflection.Assembly;

namespace Zapper.Payments.ArchitectureTests;

internal static class Solution
{
    public static Assembly Domain { get; } = typeof(Payment).Assembly;
    public static Assembly Application { get; } = typeof(PaymentsDbContext).Assembly;
    public static Assembly Infrastructure { get; } = typeof(AcmeClient).Assembly;
    public static Assembly Api { get; } = Assembly.Load("Zapper.Payments.Api");
    public static Assembly Worker { get; } = Assembly.Load("Zapper.Payments.Worker");
    public static Assembly Migrator { get; } = Assembly.Load("Zapper.Payments.Migrator");
    public static Assembly Stub { get; } = Assembly.Load("Acme.Stub");

    public static Assembly[] All { get; } = [Domain, Application, Infrastructure, Api, Worker, Migrator, Stub];

    public static ArchUnitNET.Domain.Architecture Architecture { get; } = new ArchLoader().LoadAssemblies(All).Build();
}
