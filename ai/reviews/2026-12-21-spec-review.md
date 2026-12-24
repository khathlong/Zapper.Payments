# Specification review, 2026-12-21

Reviewed: `AGENTS.md`, `ai/specs/00` to `06`, `ai/decision-log.md`, the code under `src/`, and the tests, Dockerfiles, compose file and skills where a spec depends on them.

This was a reading review. Nothing was built or run, so claims about runtime behaviour come from the code as written. The original brief and Appendix A are not in what was reviewed, so `00-requirements.md` is taken as accurate.

Severity: **blocker** = implementing the spec as written would give a wrong money outcome, break the build or a test, or contradict an invariant; **should fix** = a real defect or ambiguity to settle before approval; **minor** = tidy-up.

## Summary

| Spec | Verdict | Blockers |
|---|---|---|
| 00 Requirements | Ready to approve after small fixes | none |
| 01 Payment submission | **Not ready** | G-05 |
| 02 Acme client | **Not ready** | C-01, F-01 |
| 03 Webhooks and inbox | **Not ready** | A-01, G-01, G-02 |
| 04 Outbox and reconciler | **Not ready** | G-03, G-04, T-01 |
| 05 State machine | **Not ready** | G-01, G-02, G-05 |
| 06 Daily summary | **Not ready** | F-02, G-06 |

The five that matter most:

1. **G-01:** a Payment Advice overwrites a partial authorisation with the requested amount.
2. **G-02:** the same Advice erases the cardholder message.
3. **G-03:** a payment can be charged long after it expired.
4. **A-01 and F-02:** specs 03 and 06 as placed would fail an architecture test and the container build.
5. **F-01:** the transliteration method in spec 02 does nothing with this build's settings.

---

## 1. Coverage

"AC" means an acceptance criterion tagged with that ID. A spec that only names an ID in its "Covers" line has no AC for it.

### REQ

| ID | Specs and acceptance criteria | Flag |
|---|---|---|
| REQ-01 | none (Setup) | **No AC** |
| REQ-02 | none (Setup) | **No AC** |
| REQ-03 | none (Setup) | **No AC** |
| REQ-04 | none (Stub) | **No AC** |
| REQ-05 | none (Setup) | **No AC** |
| REQ-06 | 02 AC-10; 04 AC-08 | |
| REQ-07 | 02 §10 and each spec's Observability section | **No AC** |
| REQ-08 | each spec's Tests section | **No AC** |
| REQ-09 | none (Setup) | **No AC**; see Q-07 |
| REQ-10 | none (Setup) | **No AC** |
| REQ-11 | none (Setup) | **No AC** |
| REQ-12 | 01 AC-01, AC-06 | |
| REQ-13 | 01 AC-01, AC-05 | |
| REQ-14 | 01 AC-07, AC-08 | |
| REQ-15 | 03, 05 (Covers only) | **No AC** |
| REQ-16 | 03 AC-13; 05 AC-13; 06 AC-06 | |
| REQ-17 | 04 AC-01; 05 AC-01 | |
| REQ-18 | 04 AC-02; 05 AC-02 | |
| REQ-19 | 01 AC-02, AC-04 | |
| REQ-20 | 03 AC-05; 05 AC-03 | |
| REQ-21 | 03 AC-06, AC-10; 05 AC-04, AC-05 | |
| REQ-22 | 03 AC-07; 05 AC-06 | |
| REQ-23 | 03 AC-06; 05 AC-04 | |
| REQ-24 | 02 AC-08, AC-12; 04 AC-03; 05 AC-10 | |
| REQ-25 | none (Docs) | **No AC** |
| REQ-26 | 01 (Covers only) | **No AC** |
| REQ-27 | 05 (Covers only) | **No AC** |
| REQ-28 | 03 (Covers only) | **No AC** |
| REQ-29 | 02 AC-11 | |
| REQ-30 | 06 AC-01, AC-07, AC-10 | |
| REQ-31 | 06 AC-08, AC-09 | |
| REQ-32 | none (Docs) | **No AC** |
| REQ-33 | none (Setup, README) | **No AC** |
| REQ-34 | 04 AC-10 | SOLUTION.md half has no AC |
| REQ-35 | none (Docs) | **No AC** |
| REQ-36 | none (Docs) | **No AC** |
| REQ-37 | none (Setup, Skills) | **No AC** |
| REQ-38 | 02 §1 and checklist | **No AC** |
| REQ-39 | none (Docs) | **No AC** |
| REQ-40 | none (Docs) | **No AC** |
| REQ-41 | none (Video) | **No AC** |

### ACME

| ID | Specs and acceptance criteria | Flag |
|---|---|---|
| ACME-01 | 02 AC-01 | |
| ACME-02 | 02 AC-01 | |
| ACME-03 | 02 AC-01 | |
| ACME-04 | 02 AC-02 | |
| ACME-05 | 02 AC-03; 03 AC-12 | |
| ACME-06 | 02 AC-04 | |
| ACME-07 | 01 AC-09; 04 AC-07 | |
| ACME-08 | 01 AC-09; 04 AC-12 | |
| ACME-09 | 02 AC-01, AC-06 | |
| ACME-10 | 02 AC-07, AC-09; 04 AC-06 | |
| ACME-11 | 02 §8 (Covers only) | **No AC** |
| ACME-12 | 02 AC-08, AC-12; 04 AC-03 | |
| ACME-13 | 02 AC-03; 04 AC-09 | |
| ACME-14 | 03 AC-01, AC-02, AC-11 | |
| ACME-15 | 03 AC-03 | |
| ACME-16 | 03 AC-08; 06 AC-03, AC-04 | |
| ACME-17 | 02 AC-05; 05 AC-12; 06 AC-05 | |
| ACME-18 | 05 AC-09 | |

### DEC

| ID | Specs and acceptance criteria | Flag |
|---|---|---|
| DEC-01 | 01 AC-01 describes it but is not tagged | **No tagged AC** |
| DEC-02 | 05 §9 property tests only | **No AC** |
| DEC-03 | 03 AC-01, AC-11 touch it, not tagged; nothing asserts "stored before `200`" | **No AC** |
| DEC-04 | 04 AC-04, AC-05; 05 AC-11 | |
| DEC-05 | 05 AC-07, AC-08, AC-11 | |
| DEC-06 | 01 AC-03 | |
| DEC-07 | 03 AC-04 (webhook secret only; nothing for the previous Advice password) | partial |
| DEC-08 | 03 AC-09 | |
| DEC-09 | 02 AC-10 | |
| DEC-10 | 06 AC-02, AC-03 | |
| DEC-11 | 01 (Covers only) | **No AC** |
| DEC-12 | 01 (Covers only) | **No AC** |
| DEC-13 | 01 AC-10; 04 AC-11 | 03 has no AC for the inbox hop |
| DEC-14 | 05 AC-02 | |

- **V-01, should fix.** `00-requirements.md` and specs 01, 03, 05. REQ-15, 26, 27, 28, ACME-11 and DEC-01, 02, 03, 11, 12 are behaviour with no tagged AC. *Fix:* add one AC each, or tag the existing AC that proves it.
- **V-02, minor.** `00-requirements.md`. The Setup, Stub, Docs and Video IDs can never have an AC. *Fix:* add a short "verified by" column (file, command or review step).
- **V-03, should fix.** `00-requirements.md` §9, specs 05 and 06, `docs/adr/`. ADR-001 to ADR-005 are cited, but `docs/adr/` is empty, although AGENTS.md §2 makes ADRs a source of truth. *Fix:* write them, or remove the references until they exist.

---

## 2. Contradictions

- **C-01, blocker.** Spec 02 §3 and §11; AGENTS.md §10; `Application/Payments/IAcmeClient.cs`. The spec makes `IAcmeClient` internal to Infrastructure, taking an `AcmePaymentRequest` and a payment ID. The code has a public port in Application taking `Payment`, `SubMerchant` and `StoredCard`. AGENTS.md §10 calls it a "port", and §5 puts ports in Application. *Fix:* decide (Q-04). Keeping the Application port is the smaller change; add `paymentId` through `Payment`.
- **C-02, should fix.** Spec 03 §3 against `Api/Security`, the decision log (restructure) and the `acme-integration` skill. The spec names `PaymentAdviceAuthenticator` and `TransactionStatusSignatureVerifier` in `Api/Webhooks`; `BasicAuthVerifier` and `HmacSignatureVerifier` already exist, with tests, in `Api/Security`. Implemented literally, there would be two of each. *Fix:* use the existing names.
- **C-03, should fix.** Spec 04 §3 against the decision log and `Worker/WorkerOptions.cs`. The spec puts `WorkerOptions` in `Infrastructure/Configuration`; it lives in Worker because each project binds what it owns. *Fix:* leave it in Worker and pass batch size and lease to `DispatchBatchAsync`.
- **C-04, should fix.** Specs 03 and 04 §3 against `Worker/Messaging`. The spec names are `InboxProcessingWorker`, `OutboxDispatchWorker` and `ReconciliationWorker`; the shells are `InboxProcessor`, `OutboxRelay` and `Reconciler`. The Worker's `InboxProcessor` would also share a name with the spec's Infrastructure `InboxProcessor`. *Fix:* state the renames in the specs (AGENTS.md §13 requires asking first).
- **C-05, should fix.** Spec 02 §8 against AGENTS.md §4. AGENTS.md says honour `Retry-After`; the spec caps it at 5 s inside the pipeline. *Fix:* when `Retry-After` exceeds the cap, do not retry in the pipeline; return `NotSent(retryAfter)` and let spec 04 reschedule.
- **C-06, minor.** Spec 02 §10 against `Telemetry.cs`. `acme.request.duration` is milliseconds in the spec and seconds in the code. *Fix:* seconds, the OpenTelemetry convention.
- **C-07, minor.** Spec 01 §3 puts exceptions in `Application/Exceptions`; the existing `ConcurrencyConflictException` is in `Application/Common`. *Fix:* use `Common`.
- **C-08, minor.** DEC-07 and spec 03 §4.1 speak of previous "credentials"; `WebhookOptions` has a previous password only, not a previous username. *Fix:* say "password".
- **C-09, minor.** AGENTS.md §4 says query first for a row "older than 24 hours"; spec 04 §4.3 uses 23 hours from `FirstSentAt`. Compatible and safer, but say that it is deliberate.

---

## 3. Architecture conformance

- **A-01, blocker.** Spec 03 §3 against spec 02 §1 and `LayerTests.Only_the_Acme_namespace_uses_Acme_contracts`. `InboxProcessor` and `NotificationEventMapper` in `Infrastructure/Notifications` deserialise types in `Infrastructure.Acme.Contracts`. The test forbids that outside the `Infrastructure.Acme` namespace, so it would fail. *Fix:* put the deserialising mapper in `Infrastructure/Acme`, returning domain `PaymentEvent` data; keep the processor in `Notifications`. Do not relax the test.
- **A-02, should fix.** Spec 03 §4.1 step 3. The Api must extract a dedupe key from an Acme payload, but the spec gives no class or project for it, and the Api may not use the wire records. *Fix:* either name an Api class that reads the few fields with `JsonDocument`, or have `IWebhookInbox` take the raw bytes and derive the key inside `Infrastructure/Acme`. The second keeps Acme knowledge in one place.
- **A-03, should fix.** Specs 01, 04 §3 and the checklists. Services are "registered in `AddInfrastructure()`", but `OutboxDispatcher` and `PaymentReconciler` depend on the Acme client, which only the Worker registers. Registering them unconditionally leaves the Api with unresolvable services. *Fix:* register them inside the `withAcmeClient` branch.
- **A-04, minor.** Spec 02 §3 moves the existing formatter classes into `Infrastructure/Acme/CardAcceptorName`. That is a restructure, which AGENTS.md §13 says to ask about. *Fix:* approve it explicitly, or leave them where they are.

No violation of one type per file or of `DependencyInjection` naming was found in the specs.

---

## 4. Fit with the existing code

- **F-01, blocker.** Spec 02 §6. Transliteration by "normalise to FormD" does nothing here: `InvariantGlobalization` is `true` in `Directory.Build.props`, and both the decision log (2026-12-20) and the `acme-integration` skill record that `string.Normalize` returns its input unchanged. `Café Señora` would become `CAF SE ORA`, and the second golden example would fail. *Fix:* specify an explicit character map (including `ß`, `ø`, `æ`, `ł`), with a space for anything unmapped.
- **F-02, blocker.** Spec 06 §4; `.dockerignore`; all three service Dockerfiles. `.dockerignore` excludes `docs/` and the Dockerfiles copy only `src/`, so the embedded `../../docs/sql/daily-summary.sql` is missing in the image build. Api, Worker and Migrator all build Infrastructure, so all three would fail. *Fix:* add `!docs/sql/` to `.dockerignore` and `COPY docs/sql/ docs/sql/` to each Dockerfile, and say so in the spec.
- **F-03, should fix.** Spec 05 §3 against `Domain/Outcomes`. The code has `SubmissionOutcome(Approved, Declined, Unresolved)` with two-field `Approved` and `Declined`. The spec introduces `GatewayOutcome` without saying the old union goes. Spec 05 is implemented first, and changing these types breaks `IAcmeClient` and `AcmeClient`. *Fix:* say that 05 deletes `SubmissionOutcome` and `Unresolved` and updates the port in the same change.
- **F-04, should fix.** Spec 02 §3 against `Infrastructure/Acme/Contracts`. In the code `AcmePaymentRequest` is the envelope and `PaymentRequest` the body; in the spec `AcmePaymentRequest` is the body and `AcmePaymentRequestEnvelope` the envelope. `AcmeJson` (in `Contracts`) already does what `AcmeJsonOptions` describes. *Fix:* adopt the existing names, or list the renames.
- **F-05, should fix.** `acme_interactions` schema against spec 02 §9. `request_body` is `jsonb NOT NULL` and `response_body` is `jsonb`. A query is a GET with no body (the entity default `""` is not valid JSON), and a `502` may return HTML. Either insert would fail, possibly after Acme has approved. *Fix:* make `request_body` nullable or store `{}`; store non-JSON responses wrapped as a JSON string; never let an audit failure replace the call's outcome.
- **F-06, should fix.** `.env.example` and `docker-compose.yml` lack `ACME_ADVICE_PASSWORD_PREVIOUS` and `ACME_WEBHOOK_SECRET_PREVIOUS`, so DEC-07 cannot be exercised in compose. `OUTBOX_LEASE_SECONDS` is still 60 (already noted in D-14). *Fix:* add them to spec 03's checklist.
- **F-07, minor.** App models differ from the specs: `SubmitPaymentRequest` has `CurrencyCode` (DEC-12 forbids it) and no upper amount or character rule; `PaymentResponse` has `ResponseCode` and `ClientMessage` but no `message` or `retryable`; `DailySummaryLine` uses `…Amount` where spec 06 uses `…Value` and lacks `TradingName`, `NetValue`, `UnresolvedCount`, `AttentionCount`. *Fix:* say that the shells are replaced.
- **F-08, minor.** `payments.submitted_at` and `response_description` exist, but no spec fills them. *Fix:* use `submitted_at` as the last send time (G-04), and set or drop the other.
- **F-09, minor.** The registered pipeline differs from spec 02 §8 (concurrency 40 with queue 100, limiter queue 100, no total timeout). Expected of a shell; the spec should say it replaces these values.

**Migrations.** No clash found. The four names are distinct from `InitialCreate` and each other, and the columns they add do not exist yet. They share one model snapshot, so generate them in the implementation order (05, 01, 04, 03). `AddStoredCardToPayment` adds a required foreign key, which is safe only while `payments` is empty. Removing the enum value `RequiresAttention` needs no DDL.

---

## 5. Testability

- **T-01, blocker.** Spec 04 AC-03 and the stub. The stub hangs for 35 s (`HangDuration`) and the attempt timeout is also 35 s, so the call may succeed or time out. The test is a race. *Fix:* make the stub hang configurable and well above the timeout, and lower the timeout in tests.
- **T-02, should fix.** Spec 04 AC-06. The stub returns `429` once per `TransactionID`, and the pipeline retries it inside the same call, so the row is never rescheduled. *Fix:* add a stub trigger that returns `429` more than three times, or test with a mocked client returning `NotSent`.
- **T-03, should fix.** Spec 04 AC-07. "One charge at the stub" cannot be observed; the stub has no endpoint that lists charges. *Fix:* add a demo endpoint, or assert on the replayed `ReconID`.
- **T-04, should fix.** Spec 02 AC-10. The Worker has no health endpoint, and "responsive" is undefined. With 40 concurrent and queue 0, 60 of 100 calls are rejected at once, so the rate assertion proves little. *Fix:* assert at most 21 calls in any sliding second at the fake handler, and state the expected `NotSent` count.
- **T-05, should fix.** Spec 05 §9. `Derive(a) == Derive(b)` compares `AttentionReasons` by reference, so equal projections with flags compare unequal. "Ordered" also does not say by what. *Fix:* sort ordinally and assert with structural equivalence.
- **T-06, should fix.** REQ-21 demonstration (spec 03 §9). With `tok_out_of_order` the synchronous response approves the payment before any refund can be sent, so no refund ever arrives before the approval. *Fix:* use an amount ending `999`, send the refund while the payment is `Unknown`, then let the query resolve it.
- **T-07, should fix.** `POST /_stub/transaction-status` needs the `rrn`, which is the `OrderNumber`; the app API never returns it. A demo of REQ-22 or REQ-23 would need a database query. *Fix:* see Q-09.
- **T-08, minor.** Spec 03 AC-06 ends "`PartiallyRefunded` or `Refunded`". Fix the amounts and name one result.
- **T-09, minor.** Spec 04 AC-10 ("finish or safely resent") and AC-11 ("trace links"). State the observable: final status and one stub charge; same trace ID on all three spans.
- **T-10, minor.** Spec 01 §4 writes `type: …/idempotency-conflict`. Give the full URI so a test can assert it.
- **T-11, minor.** Spec 06 AC-08 substitutes the variable in code, so it never proves the file runs under `psql`. *Fix:* also run `psql` inside the Testcontainers instance.

---

## 6. Gaps and risks

### Money

- **G-01, blocker.** Specs 03 §5.2 and 05 §5.2. An Advice carries `Amount`, not `AuthAmount`, and the stub sends the **requested** amount. Spec 03 puts it on the `Approved` event, and Advice has the highest precedence, so after a partial authorisation `AuthorisedAmount` is overwritten with the full amount and settlement overpays. *Fix:* take the authorised amount from the reconciler or synchronous event when one exists; use the Advice amount only as a fallback; flag a disagreement. Add an AC for `tok_partial_auth` with its Advice. See Q-02.
- **G-02, blocker.** Specs 03 §5.2 and 05 §5.2. An Advice has no `ClientMessage`, yet the authoritative event supplies it. Once the Advice arrives (almost at once with the stub), a declined payment loses its cardholder message, breaking 04 AC-02 after spec 03 lands. *Fix:* precedence decides the status; each descriptive field comes from the highest-ranked event that has a value.
- **G-03, blocker.** Spec 04 §4.3 steps 2, 4 and 6. `FirstSentAt` is committed before the call. If the Worker dies between that commit and the send, or an earlier attempt "might have" reached Acme, the row is resent at any time up to 23 hours, long after `ExpiresAt`. Acme replays only if it saw the first attempt; otherwise this is a new, late charge, which DEC-04 exists to prevent. *Fix:* past `ExpiresAt`, never submit; query, and let `404` after the grace period end as `Failed`. See Q-01.
- **G-06, blocker.** Spec 06 §3. Reversals and refunds are summed straight from `payment_events`, so adjustments on `Declined`, `Failed` or still-unresolved payments, which spec 05 refuses to apply, reduce `NetValue`. *Fix:* join to `payments` and count only adjustments on payments with an approved outcome. See Q-03.
- **G-07, should fix.** Spec 04 §4.3, `Rejected` and `ReferenceInUse` (other ID). Both append `Failed` even when an earlier **call** may have reached Acme (`FirstSentAt` already set). D-13 closed this within one call, not across calls. *Fix:* in that case append `Unknown`.
- **G-08, should fix.** Specs 03 §5.2 and 05 §5.3. Nothing handles a missing, zero or negative `transactionAmount`, an `AuthAmount` above `Amount`, or an Advice `Amount` that differs from ours. *Fix:* record an `Anomaly` and exclude the value from totals.

### Ordering, mapping and state

- **G-05, blocker.** Spec 05 §6 with `ConcurrencyRetry`. `AppendAsync` owns a transaction, but 01 (insert payment and outbox row), 03 (mark inbox row) and 04 (mark outbox row) need the append in **their** transaction. On a conflict, `ConcurrencyRetry` clears the change tracker, which silently discards the caller's pending changes. No spec mentions the execution strategy that `EnableRetryOnFailure` requires. *Fix:* define one unit of work: the retried delegate contains the whole load, append, derive and row update, inside `CreateExecutionStrategy().ExecuteAsync`, and `AppendAsync` enlists in it.
- **G-09, should fix.** Spec 04 §4.3 and §5.2. The reconciler selects `NextReconcileAt <= now`, but only the `Unknown` outcome sets it. The `reference-in-use-self` and `replay-window` paths leave it `null`, so those payments are never queried and show `Processing` for ever. *Fix:* set it whenever an `Unknown` event is appended. This is a one-line fix but must be made before approval.
- **G-04, blocker.** Spec 04 §5.3 and §7. "Last send more than 2 minutes ago" has no column (`FirstSentAt` is the first send, and on the outbox row), and the backoff schedule has no attempt counter. *Fix:* add `payments.LastSentAt` (or use `SubmittedAt`) and `payments.ReconcileAttempts`.
- **G-10, should fix.** Specs 04 §4.3, §5.3 and 05 §4. `SourceEventKey` is undefined for `Declined`, `Unknown`, `Expired`, `Failed` and `Anomaly` from dispatch and reconciler. `Anomaly` + `Failed` sharing a key would silently drop one. *Fix:* add a key table, for example `"<type>:<source>:<attempt or reason>"`.
- **G-11, should fix.** Spec 02 §7. "`200`, any other code → `Declined`" also catches a missing `ResponseDetail`, an empty code, an unreadable body and `Processing` on a submission. Other statuses (`403`, `408`, `404` on submit) have no row. *Fix:* decline only on a non-empty code with a finished `TransactionStatus`; everything unrecognised is `Unknown`.
- **G-12, should fix.** Spec 03 §5.2 table. The rows overlap (`Payment` + `00` + `Other` matches two) and have no order; a missing `ResponseCode` becomes `Declined`; an unknown `transactionType` has no row. *Fix:* evaluate anomalies first, and make every unmatched case an `Anomaly`.
- **G-13, should fix.** Spec 04 §4.3. A released row is resent without checking the payment's status, even if an Advice has already settled it. *Fix:* if the status is final, mark the row processed.
- **G-14, should fix.** Spec 04. A row that always throws (bad data, mapper bug) is reclaimed after every lease, for ever, and a payment left `Submitted` is never swept. *Fix:* cap attempts, then append `Unknown` and hand over to the reconciler; alert on old `Submitted` payments.

### Idempotency, concurrency, limits

- **G-15, should fix.** Specs 02 §8 and 04 AC-08. The rate limiter is per process, so two Workers send up to 40 requests per second against a limit of 20. *Fix:* document a single Worker, or give each instance a share. See Q-06.
- **G-16, should fix.** Schema lengths against upstream data. An over-long `ResponseCode` (3), `ClientMessage` (100), `AuthCode` (6) or dedupe key (150; `source_event_key` is 100) makes the insert throw: a webhook returns `503` until Acme gives up, and a dispatch loops. AGENTS.md forbids throwing on bad upstream data. *Fix:* truncate descriptive fields; hash over-long keys.
- **G-17, should fix.** Spec 03 §5. Acme resends only three times, and the reconciler only queries `Unknown` payments, so a refund or reversal lost during a database outage is never recovered. *Fix:* record it as a known limitation in SOLUTION.md with a recovery approach.
- **G-18, minor.** Spec 01 §5.1. The hash joins fields with `|`, which `customerId` and `subMerchantId` may contain, so different requests can hash alike. *Fix:* restrict those fields' characters or hash a JSON array.
- **G-19, minor.** Spec 03 §5.3 and §5.4 share `Attempts`: after many "not found" retries, one transient error parks the row. *Fix:* measure the 24 hours from `ReceivedAt` and count failures separately.
- **G-20, minor.** Spec 03 §4.1. A body that is not valid UTF-8, or contains NUL, cannot go into `raw_body text`. *Fix:* park with the body Base64-encoded.
- **G-21, minor.** Spec 04 §5.3. A wrong query URL or merchant ID also gives `404`, turning every `Unknown` into `Failed`. *Fix:* alert on a burst of `not-received`.
- **G-22, minor.** Spec 06 §3. State whether a group with only unresolved payments is returned (the "non-zero count" rule implies yes), and that a payment is counted once in `AttentionCount`.

---

## 7. Questions for the user

| # | Question | Suggestion |
|---|---|---|
| Q-01 | May a payment that might already have reached Acme be **resubmitted** after `ExpiresAt`? (G-03) | No: query only |
| Q-02 | Does Appendix A say whether the Advice `Amount` is the requested or the authorised amount? (G-01) | Treat it as requested unless the brief says otherwise |
| Q-03 | Should the summary count adjustments that the state machine did not apply, and both a reversal and a refund on one payment? (G-06) | Exclude unapplied ones; report both on one payment but flag it |
| Q-04 | Is `IAcmeClient` an Application port or internal to Infrastructure? (C-01) | Application port |
| Q-05 | Keep the existing class names in `Api/Security` and `Worker/Messaging`, or rename to the spec names? (C-02, C-04) | Keep Security names; decide Worker names once |
| Q-06 | Will more than one Worker ever run at once? (G-15) | One for this assignment, documented |
| Q-07 | REQ-09 asks for seeded **payments**; `SeedData` has none, and no `tok_partial_auth` or `tok_retryable_91` card. Which spec owns this? | Add to spec 01 |
| Q-08 | `demo.sh` must cover REQ-17 to REQ-24, but no spec owns it or the README and SOLUTION.md deliverables. Should there be a spec 07? | Yes, a short one |
| Q-09 | May `PaymentResponse` expose `orderNumber`, or should the stub's demo control accept something the app knows? (T-07) | Expose `orderNumber` |
| Q-10 | Is .NET 11 confirmed against the brief's .NET 8? (REQ-01, still open) | Confirm before spec 05 starts |

---

## Verdicts

- **00 Requirements: ready to approve** once V-01 to V-03 are accepted as follow-ups. No blocking findings.
- **01 Payment submission: not ready.** Blocking: G-05 (shared transaction with the projection updater). Otherwise close.
- **02 Acme client: not ready.** Blocking: C-01 (where `IAcmeClient` lives), F-01 (transliteration).
- **03 Webhooks and inbox: not ready.** Blocking: A-01 (architecture test), G-01 (authorised amount), G-02 (cardholder message).
- **04 Outbox dispatch and reconciler: not ready.** Blocking: G-03 (late charge), G-04 (missing columns), T-01 (race in AC-03). Fix G-09 at the same time.
- **05 Payment state machine: not ready.** Blocking: G-01, G-02 (precedence rules), G-05 (transaction and retry design). It is first in the implementation order, so settle these first.
- **06 Daily summary: not ready.** Blocking: F-02 (container build), G-06 (unapplied adjustments). It also inherits G-01.
