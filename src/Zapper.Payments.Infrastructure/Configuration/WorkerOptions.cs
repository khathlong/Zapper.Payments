using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;

namespace Zapper.Payments.Infrastructure.Configuration;

public sealed class WorkerOptions
{
    [ConfigurationKeyName("OUTBOX_LEASE_SECONDS")]
    [Range(1, 3600, ErrorMessage = "OUTBOX_LEASE_SECONDS must be between 1 and 3600.")]
    public int OutboxLeaseSeconds { get; set; } = 60;

    [ConfigurationKeyName("RECONCILER_INTERVAL_SECONDS")]
    [Range(1, 3600, ErrorMessage = "RECONCILER_INTERVAL_SECONDS must be between 1 and 3600.")]
    public int ReconcilerIntervalSeconds { get; set; } = 10;
}
