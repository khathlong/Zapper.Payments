# ADR-003 — Payment state derived from an append-only event log

| | |
|---|---|
| **Status** | Accepted |
| **Date** | 2026-12-21 |

## Context

Acme sends notifications more than once and out of order. A refund can arrive before the approval it refers to; a synchronous response, a Payment Advice and a transaction query can each report the same outcome, sometimes with different detail. If each message updated the payment's status directly, the final status would depend on arrival order, and a duplicate could apply a refund twice.

## Decision

Every fact about a payment is stored as an **append-only `PaymentEvent`** with a unique key per source fact. A pure function, `PaymentStateMachine.Derive(events, requestedAmount)`, recalculates the whole projection (status, amounts, messages, attention flags) from the **set** of events every time an event is added. The `payments` row stores the result for fast reads, protected by optimistic concurrency on `xmin`.

Rules that matter most:

- Outcome precedence for the status: Payment Advice > transaction query > synchronous response.
- Descriptive fields come from the highest-ranked event that has a value, so an Advice without a cardholder message does not erase one.
- The authorised amount comes from the synchronous response or the query; the Advice amount is the requested amount.
- Anomalies (over-refunds, conflicting outcomes, adjustments on unapproved payments) set an attention flag rather than throwing or changing the status.

## Consequences

- Duplicates and ordering cannot change the result, by construction. Property-based tests prove it by shuffling and duplicating generated event sets.
- The event log is the audit trail of the payment's lifecycle (REQ-27).
- Recalculating from all events costs a little more than an in-place update, but a payment has only a handful of events.
- Changing a rule changes the projection of every payment the next time it is touched; a re-projection job would be needed to apply a rule change to old payments at once.

## Alternatives considered

- **A transition table applied message by message:** familiar, but out-of-order events need a side queue and duplicates need careful guarding everywhere.
- **Full event sourcing (no projection table):** more flexible, but more machinery than this service needs.
