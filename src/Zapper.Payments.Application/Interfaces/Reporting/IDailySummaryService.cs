using Zapper.Payments.Application.Models.Reporting;

namespace Zapper.Payments.Application.Interfaces.Reporting;

public interface IDailySummaryService
{
    /// <summary>Summarises what happened on one SAST calendar day, as known now.</summary>
    Task<DailySummaryResponse> GetAsync(DateOnly reportDate, CancellationToken cancellationToken);
}
