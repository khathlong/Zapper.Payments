# ADR-004 — Daily summary: SAST day, counted on the event's own date

| | |
|---|---|
| **Status** | Accepted |
| **Date** | 2026-12-21 |

## Context

The daily summary feeds merchant settlement. A refund or reversal can arrive days after the payment; notifications can arrive late or more than once; and "a day" must be defined in a time zone.

## Decision

- A day is the **SAST** calendar day (UTC+02:00, no daylight saving).
- Each item counts on the date it **happened at Acme**: approvals and declines on their outcome time, reversals and refunds on their own date. Our receive time is used only when Acme gives no time.
- Approved value is the **authorised** amount; declined value is the requested amount.
- Reversals and refunds count only on payments with an approved outcome.
- Unresolved payments are reported separately (`UnresolvedCount`); flagged payments are counted (`AttentionCount`).
- A `NetValue` column gives approved minus reversals minus refunds.
- One SQL file is both the `psql`-runnable query and the source the API embeds.

## Consequences

- A closed day is never restated by a later refund; the refund appears on its own day, as settlement expects.
- Re-running a past day can still change if a late notification changes an outcome, so a day should be settled only after a buffer.
- Figures are gross by event: a payment approved and refunded on the same day appears in both columns.

## Alternatives considered

- **Count adjustments against the original payment's day:** shows a payment's full story in one place, but rewrites days that may already be settled.
- **UTC days:** simpler in code, but do not match how Zapper and its merchants count a day.
