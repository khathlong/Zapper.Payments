# 04 — Outbox dispatch and reconciler

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-06, REQ-13, REQ-17, REQ-18, REQ-24, REQ-34, ACME-07, ACME-08, ACME-10, ACME-12, ACME-13, DEC-01, DEC-04, DEC-09, DEC-13, DEC-15, DEC-18 |
| **Depends on** | 01, 02, 05, 07 (stub triggers for tests) |
| **Implementation order** | 5th |
| **Last updated** | 2026-12-21 (revised after spec review and recheck) |

## 1. Purpose

Send accepted payments to Acme reliably, and settle every payment whose outcome is unknown. Two Worker loops:

- **Outbox dispatch** sends each `SubmitPayment` row, at least once and safely: every resend reuses the same `TransactionID`, so Acme replays rather than charges again (ACME-07). It **never sends after the payment's expiry** (DEC-04, Q-01).
- **Reconciler** asks Acme what happened to payments left `Unknown`, stuck in `Submitted`, or approved without a confirmed authorised amount, using the transaction query only, never a new submission (ACME-12).

## 2. Scope

**In scope:** claiming, expiry, sending, retry scheduling, handling every `GatewayOutcome`, the reconciler sweep, graceful shutdown.
**Out of scope:** the wire format and transport resilience (02); combining events into status (05).

## 3. Placement

| Piece | Project / folder |
|---|---|
| `IOutboxDispatcherService`, `IPaymentReconcilerService`, `DispatchBatchResult`, `ReconcileBatchResult` | `Application/Payments` |
| `OutboxDispatcherService`, `PaymentReconcilerService`, `OutcomeEventHelper` | `Infrastructure/Payments`, registered **inside the `withAcmeClient` branch** of `AddInfrastructure()` (they need `IAcmeClientService`; the Api must not resolve them) |
| `OutboxDispatchWorker`, `ReconciliationWorker` | `Worker` (**rename** the shells `OutboxRelay` → `OutboxDispatchWorker`, `Reconciler` → `ReconciliationWorker`; Q-05) |
| `WorkerOptions` (intervals, batch sizes, lease) | `Worker` (existing location). The Worker passes batch size and lease to `DispatchBatchAsync(batchSize, lease, ct)` and `ReconcileBatchAsync(batchSize, ct)` (C-03). |

## 4. Outbox dispatch

### 4.1 Loop

`OutboxDispatchWorker` calls `DispatchBatchAsync` every 500 ms, and immediately again when a batch was full. Batch size 10.

### 4.2 Claiming

```sql
SELECT … FROM outbox_messages
WHERE processed_at IS NULL AND available_at <= @now
  AND (locked_until IS NULL OR locked_until < @now)
ORDER BY available_at
LIMIT @batchSize
FOR UPDATE SKIP LOCKED;
```

Set `LockedBy` (instance ID), `LockedUntil = now + lease` and `ClaimCount++`, commit. Handle rows in parallel up to the batch size (the shared limiter in spec 02 caps the real rate). Restore the stored `TraceParent` as the parent span (DEC-13).

### 4.3 Handling one row

All database work below uses `ConcurrencyRetryHelper.ExecuteAsync` (spec 05 §7). **The Acme call is never inside it.** "Might have reached Acme" means `FirstSentAt` was already set **before** this attempt began.

1. **Load** the payment, its stored card and sub-merchant.
2. **Already settled (G-13):** if the payment's status is `Approved`, `Declined`, `Failed`, `Reversed`, `PartiallyRefunded` or `Refunded` (an Advice may have settled it), mark the row processed and stop.
3. **Expired (G-03, Q-01):** if `now > ExpiresAt`, **never send**:
   - `FirstSentAt` null → append `Expired`; the payment becomes `Failed`. Nothing was charged.
   - `FirstSentAt` set → append `Unknown` (reason `expired-after-possible-send`); the reconciler queries Acme and either finds the outcome or, on `404` after the grace period, fails it.
   - Mark processed.
4. **Too many attempts (G-14, N-20):** if `Attempts ≥ 5` (send attempts) **or** `ClaimCount ≥ 10` (claims, which also counts rows that failed before sending), treat as in step 3 (`Failed` with reason `dispatch-attempts-exhausted` if never sent; otherwise `Unknown`), mark processed, log `Error`.
5. **Record the attempt** (one `ConcurrencyRetryHelper` unit): `Attempts++`, set `FirstSentAt` if null, set `Payment.LastSentAt = now`, append `Submitted` (key `submitted:{attempt}`), commit. Committing **before** the call means a crash mid-call still records that the request may have reached Acme, which switches off silent expiry for this payment.
6. **Call** `IAcmeClientService.SubmitPaymentAsync(payment, card, subMerchant, ct)`.
7. **Handle the outcome** (one `ConcurrencyRetryHelper` unit):

| `GatewayOutcome` | Events appended | Row |
|---|---|---|
| `Approved` | `Approved` (`SyncResponse`, key `sync:{attempt}`) with authorised amount, auth code, recon ID, message | Processed |
| `Declined` | `Declined` (`SyncResponse`, key `sync:{attempt}`) with code and message | Processed |
| `Unknown(reason)` | `Unknown` (key `unknown:{reason}:{attempt}`) | Processed |
| `ReferenceInUse(id)`, `id == TransactionId` | `Unknown` (`reference-in-use-self`) | Processed |
| `ReferenceInUse(id)`, other ID | `Anomaly` (`rrn-collision`), then `Unknown` if it might have reached Acme, else `Failed` (`rrn-collision`) (G-07) | Processed |
| `Rejected` | `Anomaly` (`request-rejected`), then `Unknown` if it might have reached Acme, else `Failed` (`request-rejected`) (G-07); log `Error` | Processed |
| `NotSent(retryAfter)` | none. Restore `FirstSentAt` to its value before this attempt | Released: `AvailableAt = now + max(retryAfter, backoff)` |
| `Misconfigured` | none. Restore `FirstSentAt`; log `Error`; increment `acme.misconfigured` | Released with backoff |
| `Pending`, `NotFound` (not expected on submit) | `Unknown` (`unexpected-submit-result`) | Processed |

   Every path that produces `Unknown` gets `NextReconcileAt` set by the projection updater (spec 05 §7, G-09).

8. **Unexpected exception** anywhere in steps 1–7: roll back the current unit, set `LastError` (type and message), release the row with backoff. Step 4 caps how often this repeats.

Backoff for released rows: 1 s, 2 s, 5 s, 10 s, 30 s.

### 4.4 Why at-least-once is safe

A row can be claimed twice: the Worker can die after Acme processed the request but before the row was marked processed. When the lease expires the row is claimed again. If it is still inside its expiry it is resent with the **same `TransactionID`**, and Acme replays the stored outcome (ACME-07); if the expiry has passed, step 3 sends nothing and the reconciler queries instead.

**The lease must outlast the longest possible call**, or a second Worker could resend while the first call is still in flight. Startup validation therefore requires `OUTBOX_LEASE_SECONDS ≥` the client's total timeout (60 s) + 15 s; the default becomes **90 s** (set in `docker-compose.yml` and `.env.example`). With a 60 s expiry, this means that in production settings a crashed attempt is always resolved **by query, never by resend**: the safest outcome. The resend path in AC-07 is exercised with a shortened test lease and expiry (N-14).

Startup validation also requires `PAYMENT_SUBMISSION_EXPIRY_SECONDS` < 23 hours, so a resend can never fall outside Acme's 24-hour replay window (C-09).

## 5. Reconciler

### 5.1 Loop

`ReconciliationWorker` calls `ReconcileBatchAsync` every `RECONCILER_INTERVAL_SECONDS`. Batch size 5, so queries never crowd out submissions within the shared budget (DEC-09).

### 5.2 Selection

```sql
SELECT … FROM payments
WHERE (status = 'Unknown' AND next_reconcile_at <= @now)
   OR (status = 'Submitted' AND last_sent_at < @now - interval '5 minutes'
       AND (next_reconcile_at IS NULL OR next_reconcile_at <= @now))
   OR (status IN ('Approved', 'PartiallyRefunded', 'Refunded', 'Reversed')
       AND authorised_amount IS NULL AND next_reconcile_at <= @now)
ORDER BY coalesce(next_reconcile_at, last_sent_at)
LIMIT @batchSize
FOR UPDATE SKIP LOCKED;
```

- The second condition catches payments stuck in `Submitted` (a Worker died after step 5) (G-14), and respects backoff once they have been queried (N-07).
- The third catches payments **approved without a confirmed authorised amount** (only the Advice arrived; N-01, DEC-15). A query result fills in `AuthorisedAmount` through a `Reconciler` `Approved` event.

The claim (select and set `NextReconcileAt = now + 60 s`) runs inside `ConcurrencyRetryHelper` like every other write to `payments`, then commits (N-19).

### 5.3 Handling one payment

`ReconcileAttempts++`, then `IAcmeClientService.QueryTransactionAsync(payment, ct)` (outside any transaction), then one `ConcurrencyRetryHelper` unit:

| Outcome | Action |
|---|---|
| `Approved` / `Declined` | Append the event (`Reconciler`, key `rttq:{code}`), carrying `AuthorisedAmount` from the query |
| `Pending` | Leave as is; schedule next query |
| `NotFound` | Acme never received it. If `LastSentAt` is **more than 2 minutes** ago, append `Failed` (`not-received`) and increment `reconciler.not_received`; otherwise schedule next query (a request can still be in flight) |
| `NotSent`, `Unknown`, `Misconfigured`, other | Schedule next query |

Next query: `NextReconcileAt = now + backoff(ReconcileAttempts)`: 10 s, 30 s, 1 min, 5 min, 15 min, then hourly. When `now − FirstSentAt > 24 h`, append `Anomaly` (`unresolved-24h`, key `anomaly:unresolved-24h:payment`, so only once) and keep querying hourly.

The reconciler **only queries**. It never calls `SubmitPaymentAsync`.

A burst of `not-received` results can mean a wrong query URL or merchant ID rather than lost payments; SOLUTION.md defines an alarm on `reconciler.not_received` (G-21).

## 6. Graceful shutdown (REQ-34)

- On `SIGTERM`, both loops **stop claiming** immediately.
- In-flight calls may finish: Acme calls use a token cancelled only when `HostOptions.ShutdownTimeout` (45 s) is nearly spent, above the 35 s attempt timeout. Compose and ECS allow 60 s before `SIGKILL`.
- If a call is still cut off, its row keeps its lease and is not marked processed. After the lease expires another Worker handles it under section 4.3: resent with the same `TransactionID` if still inside the expiry, otherwise left to the reconciler. Nothing is lost and nothing is charged twice.
- Log `Information` on stop with the number of rows finished during shutdown.

## 7. Data changes

| Table | Change |
|---|---|
| `outbox_messages` | Add `FirstSentAt` (timestamptz, null), `ClaimCount` (int, default 0) |
| `payments` | Rename `SubmittedAt` → `LastSentAt` (time of the most recent send attempt; F-08) |
| `payments` | Add `ReconcileAttempts` (int, default 0) (G-04). `NextReconcileAt` already exists from spec 05 (N-02). |
| `payments` | Partial index on `(next_reconcile_at)` where `status = 'Unknown' OR authorised_amount IS NULL`; partial index on `(last_sent_at)` where `status = 'Submitted'` |

One migration: `AddDispatchAndReconcileFields`.

## 8. Observability

- Spans `outbox.dispatch` (tags `payment.id`, `outcome`, `attempt`) and `reconciler.query` (tags `payment.id`, `outcome`).
- Counters `outbox.dispatched` (tag `outcome`), `payments.expired`, `reconciler.resolved` (tag `outcome`), `reconciler.not_received`, `acme.misconfigured`.
- Gauges `outbox.backlog.age`, `payments.unknown`, `payments.unknown.oldest_age`, `payments.submitted.oldest_age`.

## 9. Acceptance criteria

Tests use a short `ACME_REQUEST_TIMEOUT_SECONDS` (2 s) against a stub hang of 5 s, so timeout tests are deterministic (T-01, spec 07).

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | A new payment with `tok_approve` is sent and ends `Approved` with the authorised amount. | REQ-17, REQ-13 |
| AC-02 | `tok_decline_51` ends `Declined` with the cardholder message; `retryable` false. | REQ-18 |
| AC-03 | A hang-trigger amount times out → `Unknown`; the reconciler then resolves it to `Approved` through the query. The stub's charge record shows **one** submission. | REQ-24, ACME-12 |
| AC-04 | With the stub stopped (connections refused), a payment that is never sent within its expiry ends `Failed`; when the stub returns, it is never sent. Proof comes from **our** audit table: no `acme_interactions` row for that payment has an HTTP status (the stub's in-memory records do not survive a restart; N-21). | DEC-04, N-03 |
| AC-05 | A payment whose first attempt may have reached Acme and whose expiry then passes is **never resubmitted**; it becomes `Unknown` and is resolved by query. | DEC-04, G-03 |
| AC-06 | Using the repeated-`429` trigger, the call returns `NotSent`, the row is rescheduled after `Retry-After`, and the payment is later sent and approved. | ACME-10, T-02 |
| AC-07 | A Worker crash after Acme approved but before the row was marked processed: the row is resent with the same `TransactionID`, the stub replays the outcome (same `ReconID`), the payment ends `Approved`, and the stub records one charge. | ACME-07, T-03 |
| AC-08 | Two dispatcher instances never send the same row concurrently. | REQ-06 |
| AC-09 | A query returning `404` within 2 minutes of the last send is retried; after 2 minutes the payment becomes `Failed`. | ACME-13 |
| AC-10 | Stopping the Worker during a slow call: the payment ends with a final status and the stub records one charge. | REQ-34, T-09 |
| AC-11 | The app request span, the dispatch span and the Acme call span share one trace ID. | DEC-13, T-09 |
| AC-12 | A payment already `Approved` by an Advice whose outbox row is released is not resent; the row is marked processed. | G-13, ACME-08 |
| AC-13 | A payment left in `Submitted` for over 5 minutes is picked up and resolved by the reconciler. | G-14 |
| AC-14 | `ReferenceInUse` with our own `TransactionID` leads to `Unknown` and then a query, never `Failed`. | ACME-08 |
| AC-15 | Partial authorisation with a lost synchronous response (`tok_partial_auth`, amount ending `7779`, spec 07): the Advice makes the payment `Approved` with `authorisedAmount` null; the reconciler queries it and sets `authorisedAmount` to half the amount. | DEC-15, N-01 |
| AC-16 | A `503` then `429` (`Retry-After` 30) within one call leaves the payment `Unknown` and resolved by query, never `Failed` at expiry. | DEC-18, N-04 |
| AC-17 | A row that throws before sending on every claim is handled by the attempt cap after 10 claims (`Failed` if never sent). | N-20 |

## 10. Tests

- **Unit:** the step 2–7 decision table with Moq on `IAcmeClientService` and `FakeTimeProvider`; expiry, attempt cap and backoff schedules.
- **Integration (Testcontainers + stub):** AC-01 to AC-14. AC-07 cancels the dispatcher after the call returns and before step 7 commits. AC-08 runs two dispatcher instances on the same rows.

## 11. Resolved decisions

Decided by the user on 2026-12-21.

| Question | Decision |
|---|---|
| Expiry for an unsent payment | 60 s. |
| Grace before trusting a `404` query | 2 minutes after the last send. |
| Resubmit after expiry when it may have reached Acme (Q-01) | **No.** Query only; `404` after the grace period ends as `Failed`. |
| Worker class names (Q-05) | `OutboxDispatchWorker`, `InboxProcessingWorker`, `ReconciliationWorker`. |

## 12. Implementation checklist

- [x] Migration `AddDispatchAndReconcileFields`
- [x] `IOutboxDispatcherService`, `IPaymentReconcilerService` in Application
- [x] `OutboxDispatcherService`, `PaymentReconcilerService`, `OutcomeEventHelper`, registered in the `withAcmeClient` branch
- [x] Rename and implement `OutboxDispatchWorker`, `ReconciliationWorker`; `WorkerOptions` stays in Worker
- [x] Startup validation: expiry < 23 h; lease ≥ total timeout + 15 s
- [x] `OUTBOX_LEASE_SECONDS=90` in `docker-compose.yml` and `.env.example`
- [x] Graceful shutdown behaviour and logging
- [x] Telemetry
- [x] Unit and integration tests, REQ-tagged
- [x] Suggested commit message in `ai/commit-notes.md`
