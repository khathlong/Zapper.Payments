using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;

namespace Zapper.Payments.Infrastructure.Models.Notifications;

/// <summary>What one unit of work did with an inbox row, reported once it has committed.</summary>
/// <param name="Outcome">"processed", "rescheduled", "parked" or "skipped".</param>
internal sealed record InboxRowResult(
    string Outcome,
    Payment? Payment = null,
    PaymentEventType? EventType = null,
    string? ParkedReason = null);
