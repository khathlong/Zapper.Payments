using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Zapper.Payments.Infrastructure.Observability;

public static class Telemetry
{
    public const string Name = "Zapper.Payments";

    public static ActivitySource ActivitySource { get; } = new(Name);

    public static Meter Meter { get; } = new(Name);

    public static Histogram<double> AcmeRequestDuration { get; } = Meter.CreateHistogram<double>("acme.request.duration", "s");

    /// <summary>Tag each measurement with "code" (ResponseDetail.Code).</summary>
    public static Counter<long> AcmeResponses { get; } = Meter.CreateCounter<long>("acme.responses");

    public static Counter<long> AcmeRateLimited { get; } = Meter.CreateCounter<long>("acme.rate_limited");

    public static Gauge<double> OutboxBacklogAge { get; } = Meter.CreateGauge<double>("outbox.backlog.age", "s");

    public static Gauge<double> InboxBacklogAge { get; } = Meter.CreateGauge<double>("inbox.backlog.age", "s");

    public static Gauge<long> PaymentsUnknown { get; } = Meter.CreateGauge<long>("payments.unknown");

    public static Counter<long> WebhookAuthFailures { get; } = Meter.CreateCounter<long>("webhooks.auth_failures");
}
