using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Zapper.Payments.Infrastructure.Constants;

namespace Zapper.Payments.Worker.Options;

public sealed class WorkerOptions
{
    // A shorter lease would let a second instance resend while the first call is still in flight.
    [ConfigurationKeyName("OUTBOX_LEASE_SECONDS")]
    [Range(
        DispatchConstants.MinimumOutboxLeaseSeconds,
        3600,
        ErrorMessage = "OUTBOX_LEASE_SECONDS must be at least 15 s above the Acme total timeout, and at most 3600.")]
    public int OutboxLeaseSeconds { get; set; } = 90;

    [ConfigurationKeyName("RECONCILER_INTERVAL_SECONDS")]
    [Range(1, 3600, ErrorMessage = "RECONCILER_INTERVAL_SECONDS must be between 1 and 3600.")]
    public int ReconcilerIntervalSeconds { get; set; } = 10;
}
