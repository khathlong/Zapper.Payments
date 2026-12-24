using System.Diagnostics;
using System.Diagnostics.Metrics;
using Zapper.Payments.Infrastructure.Constants;

namespace Zapper.Payments.Infrastructure.Observability;

public static class Telemetry
{
    public static ActivitySource ActivitySource { get; } = new(TelemetryConstants.Name);

    public static Meter Meter { get; } = new(TelemetryConstants.Name);

    /// <summary>Tag each measurement with "result": accepted, replayed, conflict or rejected.</summary>
    public static Counter<long> PaymentsSubmitted { get; } = Meter.CreateCounter<long>("payments.submitted");

    public static Histogram<double> AcmeRequestDuration { get; } = Meter.CreateHistogram<double>("acme.request.duration", "s");

    /// <summary>Tagged with "operation", "http_status" and "code" (ResponseDetail.Code).</summary>
    public static Counter<long> AcmeResponses { get; } = Meter.CreateCounter<long>("acme.responses");

    public static Counter<long> AcmeRateLimited { get; } = Meter.CreateCounter<long>("acme.rate_limited");

    public static Counter<long> AcmeAuditFailures { get; } = Meter.CreateCounter<long>("acme.audit_failures");

    /// <summary>0 closed, 1 half-open, 2 open.</summary>
    public static Gauge<int> AcmeCircuitState { get; } = Meter.CreateGauge<int>("acme.circuit.state");

    public static Gauge<double> OutboxBacklogAge { get; } = Meter.CreateGauge<double>("outbox.backlog.age", "s");

    public static Gauge<double> InboxBacklogAge { get; } = Meter.CreateGauge<double>("inbox.backlog.age", "s");

    public static Gauge<long> InboxParked { get; } = Meter.CreateGauge<long>("inbox.parked");

    public static Gauge<long> PaymentsUnknown { get; } = Meter.CreateGauge<long>("payments.unknown");

    public static Gauge<double> PaymentsUnknownOldestAge { get; } =
        Meter.CreateGauge<double>("payments.unknown.oldest_age", "s");

    public static Gauge<double> PaymentsSubmittedOldestAge { get; } =
        Meter.CreateGauge<double>("payments.submitted.oldest_age", "s");

    /// <summary>Tagged with "outcome".</summary>
    public static Counter<long> OutboxDispatched { get; } = Meter.CreateCounter<long>("outbox.dispatched");

    public static Counter<long> PaymentsExpired { get; } = Meter.CreateCounter<long>("payments.expired");

    /// <summary>Tagged with "outcome".</summary>
    public static Counter<long> ReconcilerResolved { get; } = Meter.CreateCounter<long>("reconciler.resolved");

    public static Counter<long> ReconcilerNotReceived { get; } = Meter.CreateCounter<long>("reconciler.not_received");

    public static Counter<long> AcmeMisconfigured { get; } = Meter.CreateCounter<long>("acme.misconfigured");

    /// <summary>Tagged with "source" and "result".</summary>
    public static Counter<long> WebhooksReceived { get; } = Meter.CreateCounter<long>("webhooks.received");

    /// <summary>Tagged with "source" and "outcome".</summary>
    public static Counter<long> InboxProcessed { get; } = Meter.CreateCounter<long>("inbox.processed");

    /// <summary>Tagged with "endpoint".</summary>
    public static Counter<long> WebhookAuthFailures { get; } = Meter.CreateCounter<long>("webhooks.auth_failures");
}
