using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Domain.Outcomes;
using Zapper.Payments.Infrastructure.Models.Payments;

namespace Zapper.Payments.Infrastructure.Helpers.Payments;

/// <summary>The events the dispatcher and reconciler append (spec 04 §4.3 and §5.3).</summary>
public static class OutcomeEventHelper
{
    private const int MaxReasonLength = 100;

    /// <param name="mightHaveReachedBefore">An earlier attempt may have reached Acme, so "failed" cannot be claimed.</param>
    public static SubmissionHandling ForSubmission(
        GatewayOutcome outcome,
        string transactionId,
        int attempt,
        bool mightHaveReachedBefore,
        DateTimeOffset now) => outcome.Value switch
        {
            Approved approved => Processed(
                Approval(approved, PaymentEventSource.SyncResponse, EventKeyHelper.SyncResponse(attempt), now)),
            Declined declined => Processed(
                Decline(declined, PaymentEventSource.SyncResponse, EventKeyHelper.SyncResponse(attempt), now)),
            Unknown unknown => Processed(Unresolved(unknown.Reason, attempt, now)),
            ReferenceInUse inUse when inUse.ExistingTransactionId == transactionId =>
                Processed(Unresolved("reference-in-use-self", attempt, now)),
            ReferenceInUse => Refused("rrn-collision", attempt, mightHaveReachedBefore, now),
            Rejected => Refused("request-rejected", attempt, mightHaveReachedBefore, now),
            NotSent notSent => new SubmissionHandling([], notSent.RetryAfter ?? TimeSpan.Zero),
            Misconfigured => new SubmissionHandling([], TimeSpan.Zero),
            _ => Processed(Unresolved("unexpected-submit-result", attempt, now)),
        };

    /// <summary>The outcome a query found, or null when it found none.</summary>
    public static PaymentEvent? ForQuery(GatewayOutcome outcome, DateTimeOffset now) => outcome.Value switch
    {
        Approved approved => Approval(
            approved, PaymentEventSource.Reconciler, EventKeyHelper.Reconciler(approved.ResponseCode), now),
        Declined declined => Decline(
            declined, PaymentEventSource.Reconciler, EventKeyHelper.Reconciler(declined.ResponseCode), now),
        _ => null,
    };

    public static PaymentEvent Submitted(int attempt, DateTimeOffset now) =>
        System(PaymentEventType.Submitted, EventKeyHelper.Submitted(attempt), now);

    public static PaymentEvent Expired(DateTimeOffset now) =>
        System(PaymentEventType.Expired, EventKeyHelper.Expired(), now);

    public static PaymentEvent Failed(string reason, DateTimeOffset now) =>
        System(PaymentEventType.Failed, EventKeyHelper.Failed(reason), now, reason);

    public static PaymentEvent Unresolved(string reason, int attempt, DateTimeOffset now) =>
        System(PaymentEventType.Unknown, EventKeyHelper.Unknown(reason, attempt), now, reason);

    public static PaymentEvent Anomaly(string reason, DateTimeOffset now) =>
        System(PaymentEventType.Anomaly, EventKeyHelper.Anomaly(reason), now, reason);

    private static SubmissionHandling Processed(params PaymentEvent[] events) => new(events, ReleaseAfter: null);

    private static SubmissionHandling Refused(string reason, int attempt, bool mightHaveReached, DateTimeOffset now) =>
        Processed(
            Anomaly(reason, now),
            mightHaveReached ? Unresolved(reason, attempt, now) : Failed(reason, now));

    private static PaymentEvent Approval(
        Approved approved, PaymentEventSource source, string key, DateTimeOffset now) => new()
        {
            EventType = PaymentEventType.Approved,
            Source = source,
            SourceEventKey = key,
            ResponseCode = approved.ResponseCode,
            ResponseSource = approved.ResponseSource,
            ClientMessage = approved.ClientMessage,
            AuthCode = approved.AuthCode,
            AuthorisedAmount = approved.AuthorisedAmount,
            ReconId = approved.ReconId,
            AcmeTransactionAt = approved.AcmeTransactionAt,
            OccurredAt = now,
        };

    private static PaymentEvent Decline(
        Declined declined, PaymentEventSource source, string key, DateTimeOffset now) => new()
        {
            EventType = PaymentEventType.Declined,
            Source = source,
            SourceEventKey = key,
            ResponseCode = declined.ResponseCode,
            ResponseSource = declined.ResponseSource,
            ClientMessage = declined.ClientMessage,
            AcmeTransactionAt = declined.AcmeTransactionAt,
            OccurredAt = now,
        };

    private static PaymentEvent System(
        PaymentEventType type, string key, DateTimeOffset now, string? reason = null) => new()
        {
            EventType = type,
            Source = PaymentEventSource.System,
            SourceEventKey = key,
            Reason = reason is { Length: > MaxReasonLength } ? reason[..MaxReasonLength] : reason,
            OccurredAt = now,
        };
}
