# 05 — Payment state machine

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-15, REQ-16, REQ-17, REQ-18, REQ-20, REQ-21, REQ-22, REQ-23, REQ-27, ACME-06, ACME-16, ACME-17, ACME-18, DEC-02, DEC-05, DEC-14, DEC-15, DEC-16 |
| **Depends on** | 00-requirements |
| **Used by** | 01, 02, 03, 04, 06, 07 |
| **Implementation order** | 1st |
| **Last updated** | 2026-12-21 (revised after spec review and recheck) |

## 1. Purpose

Decide a payment's status from everything we know about it, in a way that **cannot be broken by duplicates or ordering** (DEC-02, ADR-003).

Every fact about a payment is an append-only `PaymentEvent`. The status is not updated message by message; it is **recalculated from the full set of the payment's events** by one pure function. Because the function reads the whole set, arrival order cannot change the answer, and a duplicate (removed by its key) cannot either. The `payments` row holds the result as a projection for fast reads.

This spec also defines the **one way every write to a payment is made** (section 7), which the other specs use.

## 2. Scope

**In scope:** domain outcome types, event types and keys, decline classification, the derivation rules, the projection, the transaction-and-retry pattern for payment writes.
**Out of scope:** where events come from (02, 03, 04).

## 3. Placement

| Piece | Project / folder |
|---|---|
| `GatewayOutcome` union and one file per case: `Approved`, `Declined`, `Pending`, `NotFound`, `ReferenceInUse`, `NotSent`, `Unknown`, `Rejected`, `Misconfigured` | `Domain/Outcomes` |
| `PaymentStatus`, `PaymentEventType`, `PaymentEventSource` | `Domain/Entities` |
| `PaymentStateMachine` (static `Derive`) | `Domain/Payments` |
| `PaymentProjection` (result record) | `Domain/Payments` |
| `DeclineClassifierHelper`, `SourcePrecedenceHelper`, `EventKeyHelper` (key builders, section 5) | `Domain/Payments` |
| `IAcmeClientService` port (updated to return `GatewayOutcome`) | `Application/Payments` |
| `PaymentProjectionUpdaterService` (`internal`, registered by `AddInfrastructure()`) | `Infrastructure/Payments` |
| `ConcurrencyRetryHelper` (`internal`, redefined, section 7) | `Infrastructure/Persistence` (existing location) |
| `ConcurrencyConflictException` | `Application/Common` (existing) |

Domain stays pure: no I/O, no clock, no logging.

`PaymentProjectionUpdaterService` and `ConcurrencyRetryHelper` stay `internal` to Infrastructure. Other projects never call them directly; they call Application service interfaces whose Infrastructure implementations use them (for seeding, see spec 07 §6).

### Replacing the existing outcome types

`Domain/Outcomes` currently holds `SubmissionOutcome` with `Approved`, `Declined` and `Unresolved`. In the **same change**, this spec:

- deletes `SubmissionOutcome` and `Unresolved`;
- adds `GatewayOutcome` and its nine cases;
- updates `IAcmeClientService` (Application) to the signature in spec 02 §3 (`SubmitPaymentAsync(Payment, StoredCard, SubMerchant, ct)` and `QueryTransactionAsync(Payment, ct)`, both returning `GatewayOutcome`). The parameter order changes and the query takes the `Payment` (C-01);
- updates `AcmeClientService` (Infrastructure) to compile against it, mapping its current results to `Approved`, `Declined` and `Unknown`. The full mapping arrives in spec 02.

## 4. Outcome cases

| Case | Fields | Meaning |
|---|---|---|
| `Approved` | `ResponseCode`, `ResponseSource`, `ClientMessage`, `AuthCode`, `AuthorisedAmount`, `ReconId`, `AcmeTransactionAt` | The bank approved |
| `Declined` | `ResponseCode`, `ResponseSource`, `Description`, `ClientMessage`, `AcmeTransactionAt` | The bank or gateway declined |
| `Pending` | — | Acme accepted it but has not resolved it (query only) |
| `NotFound` | — | Acme has no such transaction (query only) |
| `ReferenceInUse` | `ExistingTransactionId` | `409 E09` |
| `NotSent` | `RetryAfter` | Nothing reached Acme |
| `Unknown` | `Reason` | It may have reached Acme; outcome not known |
| `Rejected` | `Code`, `Description` | Acme refused our request as invalid |
| `Misconfigured` | `Code` | Our credentials are wrong |

## 5. Events and their keys

`PaymentEvent` columns used by this spec: `EventType`, `Source`, `SourceEventKey`, `Amount`, `AuthorisedAmount`, `ResponseCode`, `ResponseSource`, `ClientMessage`, `AuthCode`, `ReconId`, `AcmeTransactionAt`, `Reason`, `OccurredAt`, `RecordedAt`.

Every producer builds its key with `EventKeyHelper`, so two different facts can never share a key and the same fact always gets the same key (G-10):

| Event | Source | `SourceEventKey` |
|---|---|---|
| `Created` | `System` | `created` |
| `Submitted` | `System` | `submitted:{attempt}` |
| `Approved` / `Declined` | `SyncResponse` | `sync:{attempt}` |
| `Approved` / `Declined` | `Reconciler` | `rttq:{responseCode}` |
| `Approved` / `Declined` / `Anomaly` | `PaymentAdvice` | `advice:{inbox dedupe key}` |
| `Reversed` / `Refunded` / `ReversalNotApplied` / `RefundNotApplied` / `Anomaly` | `TransactionStatus` | `status:{transactionUUID}` |
| `Unknown` | `System` | `unknown:{reason}:{attempt}` |
| `Expired` | `System` | `expired` |
| `Failed` | `System` | `failed:{reason}` |
| `Anomaly` (raised by our own code) | `System` | `anomaly:{reason}:{related key or "payment"}` |

Keys longer than 100 characters are replaced by `h:` + lowercase SHA-256 hex of the full key (G-16).

## 6. Derivation rules

```csharp
public static PaymentProjection Derive(IReadOnlyCollection<PaymentEvent> events, long requestedAmount);
```

`PaymentProjection`: `Status`, `AuthorisedAmount`, `RefundedAmount`, `ReversedAmount`, `ResponseCode`, `ResponseSource`, `ClientMessage`, `AuthCode`, `ReconId`, `AcmeTransactionAt`, `OutcomeAt`, `Retryable`, `RequiresAttention`, `AttentionReasons`.

`AttentionReasons` is a **string**: the distinct reasons sorted ordinally and joined with `;` (empty when none). A string keeps record equality structural, so projections compare correctly in tests (T-05).

Rules apply in this order and always read the **set** of events, never "the latest one".

### 6.1 Deduplicate

Keep one event per `SourceEventKey` (the database enforces this; the function is defensive so its tests stand alone).

### 6.2 Authorisation outcome (the status)

1. Among `Approved` and `Declined` events, the **authoritative** event is chosen by source precedence, then earliest `OccurredAt`, then `SourceEventKey` (fully deterministic):

   `PaymentAdvice` > `Reconciler` > `SyncResponse`

2. Both `Approved` and `Declined` present → attention `conflicting-outcomes`. The authoritative event still decides the status.
3. No `Approved`/`Declined`:
   - any `Failed` or `Expired` → `Failed`;
   - else any `Unknown` → `Unknown`;
   - else any `Submitted` → `Submitted`;
   - else `Pending`.
4. `Approved` alongside `Failed` or `Expired` → attention `approved-after-failed`. `Approved` wins: the money moved.

### 6.3 Descriptive fields (G-02)

Precedence decides the **status only**. Each descriptive field (`ResponseCode`, `ResponseSource`, `ClientMessage`, `AuthCode`, `ReconId`, `AcmeTransactionAt`) is taken from the **highest-ranked event of the same outcome that has a value** for that field. A Payment Advice carries no cardholder message, so a decline keeps the message from the synchronous or reconciler response.

`OutcomeAt` = `OccurredAt` of the authoritative event.

### 6.4 Authorised amount (G-01, Q-02)

The Advice `Amount` is the **requested** amount; only the synchronous response and the transaction query carry what the bank authorised (`AuthAmount`). So:

1. `AuthorisedAmount` comes **only** from the highest-ranked `Approved` event whose `AuthorisedAmount` is set (`Reconciler` > `SyncResponse`).
2. If none has one (for example the synchronous response was lost and only the Advice has arrived), `AuthorisedAmount` stays **null**: the payment is approved but its amount is **unconfirmed**. There is **no fallback** to the Advice amount (N-01, DEC-15). The reconciler queries such payments (spec 04 §5.2); the app sees `authorisedAmount: null`; the daily summary counts the payment as unresolved (spec 06).
3. An Advice `Amount` different from `requestedAmount` → attention `advice-amount-mismatch`.
4. An authorised amount greater than `requestedAmount` → use `requestedAmount` and add attention `authorised-above-requested` (G-08).
5. Not approved → `AuthorisedAmount` is null.

### 6.5 Adjustments (reversals and refunds)

`ReversedAmount` = sum of `Reversed` amounts; `RefundedAmount` = sum of `Refunded` amounts. `ReversalNotApplied` and `RefundNotApplied` are ignored. Adjustments with a missing, zero or negative amount never become `Reversed`/`Refunded` events: the producer records them as `Anomaly` (`invalid-adjustment-amount`, spec 03), so they never reach a total (G-08).

| Authorisation | Adjustments | Status | Attention |
|---|---|---|---|
| Approved, amount unconfirmed (`AuthorisedAmount` null) | any | `Approved` (adjustments held until the amount is confirmed) | none yet |
| Approved | none | `Approved` | |
| Approved | reversal(s) | `Reversed` | `reversal-amount-mismatch` if `ReversedAmount ≠ AuthorisedAmount`; `refund-and-reversal` if refunds also exist |
| Approved | refunds only, total < authorised | `PartiallyRefunded` | |
| Approved | refunds only, total = authorised | `Refunded` | |
| Approved | refunds only, total > authorised | `Refunded` | `over-refunded` |
| Declined or Failed | any | unchanged | `adjustment-on-unapproved` |
| Pending, Submitted or Unknown | any | unchanged (waiting for the outcome) | none yet |

The last row handles out-of-order delivery (REQ-21): a refund that arrives first is simply part of the set, and the moment the approval arrives the status becomes `PartiallyRefunded` or `Refunded`.

### 6.6 Anomalies

Every `Anomaly` event adds its `Reason`. Flags raised elsewhere (`currency-mismatch`, `unresolved-24h`, `rrn-collision`) are recorded as `Anomaly` events, so recalculation never loses them. `RequiresAttention` = `AttentionReasons` is not empty. Anomalies never throw and never stop the status being derived (DEC-05).

### 6.7 Retryable declines (DEC-14)

`DeclineClassifierHelper.IsRetryable(code)`: `91` → `true`; every other code → `false`. `Retryable` is `false` for every status other than `Declined`. Retrying means the app submits a **new** payment with a new `appPaymentId`.

## 7. Writing to a payment: one pattern (G-05)

Every write that touches a payment (spec 01 creation, spec 03 inbox processing, spec 04 dispatch and reconciliation) uses the same pattern, so caller changes and event appends always commit or roll back **together**:

```csharp
await ConcurrencyRetryHelper.ExecuteAsync(db, async ct =>
{
    // 1. Load everything this unit needs, fresh (tracked).
    // 2. Make the caller's own changes (insert payment, mark inbox row, mark outbox row…).
    // 3. await projectionUpdater.ApplyAsync(payment, newEvents, ct);
    // 4. await db.SaveChangesAsync(ct);
}, ct);
```

`ConcurrencyRetryHelper.ExecuteAsync` (redefined):

1. Runs inside `db.Database.CreateExecutionStrategy().ExecuteAsync(…)`, as `EnableRetryOnFailure` requires.
2. Each attempt: `ChangeTracker.Clear()`, begin a transaction, run the **whole delegate**, commit.
3. On `DbUpdateConcurrencyException` (an `xmin` conflict), roll back and run the whole delegate again from step 2: the delegate reloads its own data, so nothing is silently discarded. Maximum 3 attempts, then `ConcurrencyConflictException`.
4. The delegate must be safe to re-run: **no external calls inside it** (never call Acme inside the delegate).

`PaymentProjectionUpdaterService.ApplyAsync(payment, newEvents, ct)` owns **no** transaction. It:

1. loads the payment's **stored** events;
2. adds each new event whose `SourceEventKey` is not already among them;
3. calls `Derive(stored events + the new events just added, payment.Amount)`. A database query does not return events that are only in the change tracker, so the new events are passed in explicitly (N-12);
4. copies the projection onto the tracked `Payment`;
5. if `NextReconcileAt` is null and the payment needs a query, sets `NextReconcileAt = now + 10 s`. A payment needs a query when its status is `Unknown`, or when it is approved with `AuthorisedAmount` null (G-09, N-01; spec 04);
6. sets `UpdatedAt`.

Two writers can add the same event key at the same moment; the second then hits the unique index on `(payment_id, source_event_key)` (Postgres `23505`). `ConcurrencyRetryHelper` treats a unique violation **on that index** like an `xmin` conflict and re-runs the whole unit; on the re-run the event is already stored and is skipped. A unique violation on any other index is not retried.

The caller's `SaveChangesAsync` writes it all; `xmin` on `payments` detects a concurrent writer.

## 8. Data changes

| Table | Change |
|---|---|
| `payments` | Add `RequiresAttention` (bool, default false), `AttentionReasons` (varchar 500, default ''), `ReversedAmount` (bigint, default 0), `OutcomeAt` (timestamptz, null), `Retryable` (bool, default false) |
| `payments` | Drop `ResponseDescription` (never filled; F-08) |
| `payments` | Add `NextReconcileAt` (timestamptz, null), used by the updater in §7 (N-02; spec 04 adds only the index and its own columns) |
| `payments` | `PaymentStatus` values: `Pending`, `Submitted`, `Unknown`, `Approved`, `Declined`, `Failed`, `Reversed`, `PartiallyRefunded`, `Refunded` |
| `payment_events` | `PaymentEventType` values: `Created`, `Submitted`, `Approved`, `Declined`, `Unknown`, `Expired`, `Failed`, `Reversed`, `Refunded`, `ReversalNotApplied`, `RefundNotApplied`, `Anomaly` |
| `payment_events` | Add `AcmeTransactionAt` (timestamptz), `AuthorisedAmount` (bigint), `AuthCode` (varchar 6), `ReconId` (varchar 50), `ClientMessage` (varchar 100), `ResponseSource` (varchar 50), `Reason` (varchar 100); all nullable |
| `payment_events` | Index on `(event_type, occurred_at)` (spec 06) |

One migration: `AddStateMachineFields`. Producers truncate descriptive values to these lengths before writing (G-16).

## 9. Acceptance criteria

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | {Created, Submitted, Approved(sync)} → `Approved`. | REQ-17 |
| AC-02 | {Created, Submitted, Declined `51`(sync, message "There was not enough money in the account.")} → `Declined`, `Retryable = false`, message kept; with `91` → `Retryable = true`. | REQ-18, DEC-14 |
| AC-03 | The same event twice (same key) gives the same projection as once. | REQ-20, DEC-02 |
| AC-04 | {Approved 1999, Refunded 500} in either order → `PartiallyRefunded`, `RefundedAmount = 500`. | REQ-21, REQ-23 |
| AC-05 | {Refunded 1999} alone → status unchanged, no attention; adding {Approved 1999} → `Refunded`. | REQ-21 |
| AC-06 | {Approved 1999, Reversed 1999} → `Reversed`. | REQ-22 |
| AC-07 | {Approved 1999, Refunded 1500, Refunded 1000} → `Refunded` + `over-refunded`. | DEC-05 |
| AC-08 | {Declined, Refunded} → `Declined` + `adjustment-on-unapproved`. | DEC-05 |
| AC-09 | {Approved(sync), Declined(advice)} → `Declined` + `conflicting-outcomes`. | ACME-18, DEC-16 |
| AC-10 | {Unknown, Approved(reconciler)} → `Approved`. | REQ-24 |
| AC-11 | {Expired, Approved(advice)} → `Approved` + `approved-after-failed`. | DEC-05 |
| AC-12 | Requested 1999; {Approved(sync, authorised 1000), Approved(advice, amount 1999)} → `Approved`, `AuthorisedAmount = 1000`, no attention. A later refund of 1000 → `Refunded`. | ACME-17, DEC-15 |
| AC-12a | Requested 1999; {Approved(advice, amount 1999)} only → `Approved`, `AuthorisedAmount` null, `NextReconcileAt` set; adding {Refunded 1000} keeps `Approved`; adding {Approved(reconciler, authorised 1000)} → `Refunded`. | DEC-15, N-01 |
| AC-13 | {Declined(sync, code 51, message), Declined(advice, code 51, no message)} → message from the sync event is kept. | DEC-16 |
| AC-14 | Requested 1999; {Approved(sync, authorised 2500)} → `AuthorisedAmount = 1999` + `authorised-above-requested`. | G-08 |
| AC-15 | Two writers applying different events to one payment at once both succeed; the final projection includes both, and each writer's own changes (e.g. inbox row marked processed) are committed. Two writers applying the **same** event key at once leave exactly one event and no error. | REQ-16, REQ-15 |
| AC-16 | Every event written for a payment is kept in `payment_events` with its source and key, and is never updated or deleted. | REQ-27 |

## 10. Tests

**Property-based (FsCheck + NUnit), the centrepiece.** Generate realistic event sets for one payment (a creation, optional submissions, 0–3 authorisation events from random sources with random messages and amounts, 0–3 refunds, 0–1 reversal, random duplicates, random `OccurredAt`):

- **Order independence:** `Derive(events, r) == Derive(shuffle(events), r)`.
- **Duplicate independence:** `Derive(events, r) == Derive(events ++ duplicates(events), r)`.
- **No invented money:** `RefundedAmount ≥ 0`, `ReversedAmount ≥ 0`, `AuthorisedAmount ≤ r`, and `AuthorisedAmount` is null unless a synchronous or reconciler `Approved` event carries one.
- **Approved needs evidence:** a status in {Approved, PartiallyRefunded, Refunded, Reversed} ⇒ an `Approved` event exists.
- **Attention is explained:** `RequiresAttention` ⇔ `AttentionReasons != ""`.

Equality is record equality on `PaymentProjection` (structural, since `AttentionReasons` is a string).

**Example tests:** AC-01 to AC-14 as named, readable cases.
**Integration (Testcontainers):** AC-15 and AC-16; `ConcurrencyRetryHelper` re-runs the whole delegate after a forced `xmin` conflict and keeps the caller's changes.

## 11. Resolved decisions

Decided by the user on 2026-12-21 (recorded in `ai/decision-log.md`).

| Question | Decision |
|---|---|
| Precedence when outcomes conflict | Payment Advice > Reconciler > Synchronous response, for the **status**; descriptive fields come from the highest-ranked event that has them; conflicts are flagged. |
| Reversal smaller than the authorised amount | `Reversed` + `reversal-amount-mismatch`. |
| Advice `Amount` (Q-02) | The requested amount. The authorised amount comes from the synchronous or reconciler result; disagreement is flagged. |
| A payment with both a reversal and a refund (Q-03) | Status `Reversed`, flagged `refund-and-reversal`. |

## 12. Implementation checklist

- [x] Delete `SubmissionOutcome`/`Unresolved`; add `GatewayOutcome` and cases, one file each
- [x] Update `IAcmeClientService` and `AcmeClientService` to compile against `GatewayOutcome`
- [x] Enums in `Domain/Entities`
- [x] `PaymentStateMachine`, `PaymentProjection`, `DeclineClassifierHelper`, `SourcePrecedenceHelper`, `EventKeyHelper`
- [x] Migration `AddStateMachineFields`
- [x] Redefine `ConcurrencyRetryHelper`; add `PaymentProjectionUpdaterService`
- [x] Property-based, example and integration tests, REQ-tagged
- [x] Suggested commit message in `ai/commit-notes.md`
