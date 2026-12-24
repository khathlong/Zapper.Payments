using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Domain.Helpers.Payments;
using Zapper.Payments.Domain.Models.Payments;

namespace Zapper.Payments.Domain.Payments;

/// <summary>
/// Derives a payment's status from the whole set of its events, so that neither arrival order nor duplicates
/// can change the answer. It never throws on contradictory data; it flags it.
/// </summary>
public static class PaymentStateMachine
{
    public static PaymentProjection Derive(IReadOnlyCollection<PaymentEvent> events, long requestedAmount)
    {
        ArgumentNullException.ThrowIfNull(events);

        // Best first: source precedence, then earliest, then key.
        var ranked = events
            .OrderByDescending(e => SourcePrecedenceHelper.Rank(e.Source))
            .ThenBy(e => e.OccurredAt)
            .ThenBy(e => e.SourceEventKey, StringComparer.Ordinal)
            .DistinctBy(e => e.SourceEventKey, StringComparer.Ordinal)
            .ToList();
        var reasons = new SortedSet<string>(StringComparer.Ordinal);

        var outcomes = ranked
            .Where(e => e.EventType is PaymentEventType.Approved or PaymentEventType.Declined)
            .ToList();
        var authoritative = outcomes.FirstOrDefault();
        var sameOutcome = outcomes.Where(e => e.EventType == authoritative?.EventType).ToList();
        var anyApproved = outcomes.Any(e => e.EventType == PaymentEventType.Approved);

        if (anyApproved && outcomes.Any(e => e.EventType == PaymentEventType.Declined))
        {
            reasons.Add("conflicting-outcomes");
        }

        if (anyApproved && ranked.Any(e => e.EventType is PaymentEventType.Failed or PaymentEventType.Expired))
        {
            reasons.Add("approved-after-failed");
        }

        if (outcomes.Any(e => e.Source == PaymentEventSource.PaymentAdvice
            && e.Amount is { } advised && advised != requestedAmount))
        {
            reasons.Add("advice-amount-mismatch");
        }

        foreach (var anomaly in ranked.Where(e => e.EventType == PaymentEventType.Anomaly))
        {
            reasons.Add(anomaly.Reason ?? "unspecified");
        }

        var status = authoritative?.EventType switch
        {
            PaymentEventType.Approved => PaymentStatus.Approved,
            PaymentEventType.Declined => PaymentStatus.Declined,
            _ => StatusWithoutOutcome(ranked),
        };

        // Only the synchronous response and the query say what the bank authorised.
        long? authorised = null;
        if (status == PaymentStatus.Approved)
        {
            authorised = sameOutcome
                .Where(e => e.Source is PaymentEventSource.Reconciler or PaymentEventSource.SyncResponse)
                .Select(e => e.AuthorisedAmount)
                .FirstOrDefault(amount => amount is not null);

            if (authorised > requestedAmount)
            {
                authorised = requestedAmount;
                reasons.Add("authorised-above-requested");
            }
        }

        var refunded = Total(ranked, PaymentEventType.Refunded);
        var reversed = Total(ranked, PaymentEventType.Reversed);

        if (refunded > 0 || reversed > 0)
        {
            if (status is PaymentStatus.Declined or PaymentStatus.Failed)
            {
                reasons.Add("adjustment-on-unapproved");
            }
            else if (authorised is { } confirmed)
            {
                status = Adjust(confirmed, refunded, reversed, reasons);
            }
        }

        var responseCode = Described(sameOutcome, e => e.ResponseCode);

        return new PaymentProjection(
            status,
            authorised,
            refunded,
            reversed,
            responseCode,
            Described(sameOutcome, e => e.ResponseSource),
            Described(sameOutcome, e => e.ClientMessage),
            Described(sameOutcome, e => e.AuthCode),
            Described(sameOutcome, e => e.ReconId),
            sameOutcome.Select(e => e.AcmeTransactionAt).FirstOrDefault(at => at is not null),
            authoritative?.OccurredAt,
            status == PaymentStatus.Declined && DeclineClassifierHelper.IsRetryable(responseCode),
            reasons.Count > 0,
            string.Join(';', reasons));
    }

    private static PaymentStatus StatusWithoutOutcome(List<PaymentEvent> events)
    {
        if (events.Any(e => e.EventType is PaymentEventType.Failed or PaymentEventType.Expired))
        {
            return PaymentStatus.Failed;
        }

        if (events.Any(e => e.EventType == PaymentEventType.Unknown))
        {
            return PaymentStatus.Unknown;
        }

        return events.Any(e => e.EventType == PaymentEventType.Submitted)
            ? PaymentStatus.Submitted
            : PaymentStatus.Pending;
    }

    private static PaymentStatus Adjust(long authorised, long refunded, long reversed, SortedSet<string> reasons)
    {
        if (reversed > 0)
        {
            if (reversed != authorised)
            {
                reasons.Add("reversal-amount-mismatch");
            }

            if (refunded > 0)
            {
                reasons.Add("refund-and-reversal");
            }

            return PaymentStatus.Reversed;
        }

        if (refunded > authorised)
        {
            reasons.Add("over-refunded");
        }

        return refunded < authorised ? PaymentStatus.PartiallyRefunded : PaymentStatus.Refunded;
    }

    private static long Total(List<PaymentEvent> events, PaymentEventType type) =>
        events.Where(e => e.EventType == type && e.Amount > 0).Sum(e => e.Amount!.Value);

    private static string? Described(List<PaymentEvent> sameOutcome, Func<PaymentEvent, string?> field) =>
        sameOutcome.Select(field).FirstOrDefault(value => !string.IsNullOrEmpty(value));
}
