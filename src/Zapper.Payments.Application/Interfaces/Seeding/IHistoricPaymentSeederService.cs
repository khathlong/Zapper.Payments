using Zapper.Payments.Application.Models.Seeding;

namespace Zapper.Payments.Application.Interfaces.Seeding;

/// <summary>Writes a settled payment with its history, for demo data.</summary>
public interface IHistoricPaymentSeederService
{
    /// <summary>Returns false, writing nothing, when the <c>AppPaymentId</c> already exists.</summary>
    Task<bool> SeedAsync(HistoricPaymentSeed seed, CancellationToken cancellationToken);
}
