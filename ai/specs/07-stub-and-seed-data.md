# 07 — Acme stub scenarios and seed data

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-04, REQ-09, REQ-25 (stub catalogue), ACME-07, ACME-08, ACME-10, ACME-12, ACME-13, ACME-14, ACME-15, ACME-17, ACME-18 |
| **Depends on** | 01 (payments table), 05 (`PaymentProjectionUpdaterService`) |
| **Used by** | 02, 03, 04 (integration tests), 08 (demo) |
| **Implementation order** | 3rd (before 02, 04 and 03, whose tests need these triggers) |
| **Last updated** | 2026-12-21 (new after spec review; revised after recheck) |

## 1. Purpose

Make every required scenario **reproducible on demand**: the stub behaves according to Appendix A and offers deterministic triggers for each case, and the seed data gives the demo and the daily summary something to show (REQ-09). The stub is supporting infrastructure that the brief allows to be AI-generated; this spec fixes its behaviour so tests can rely on it.

## 2. Placement

| Piece | Project / folder |
|---|---|
| Stub endpoints, scenario selection, outcome store, webhook sender | `Acme.Stub` (shares no code with the solution) |
| Stub records | `Acme.Stub/Contracts/Payments` and `Acme.Stub/Contracts/Webhooks` (demo-control records under `Webhooks`) |
| Behaviour catalogue | `src/Acme.Stub/README.md` (SOLUTION.md links to it, REQ-25) |
| Seed definitions (readable data) | `Zapper.Payments.Migrator/Seed` |
| `IHistoricPaymentSeederService`, `HistoricPaymentSeed`, `HistoricPaymentEventSeed` | `Application/Seeding` |
| `HistoricPaymentSeederService` (`internal`; uses `ConcurrencyRetryHelper` and `PaymentProjectionUpdaterService`; registered by `AddInfrastructure()`) | `Infrastructure/Seeding` |
| `AcmeStubEntryPoint` (empty public marker class for `WebApplicationFactory<T>`) | `Acme.Stub` |

## 3. Stub configuration

| Variable | Default | Purpose |
|---|---|---|
| `ACME_STUB_HANG_SECONDS` | `45` | How long hang triggers hold the response. Always **above** `ACME_REQUEST_TIMEOUT_SECONDS` (35), so a hang always times out (T-01). Tests set 5 s against a 2 s client timeout. |
| `ACME_STUB_ADVICE_DELAY_MS` | `200` | Delay before sending a normal Advice |
| `ACME_STUB_ADVICE_URL`, `ACME_STUB_STATUS_URL`, credentials | as in compose | Webhook targets and secrets |

## 4. Scenario triggers

### Why the amount triggers change

The setup used amounts **ending** in `999`, `429` and `503`. The brief's own example amount, 1999, ends in `999`, so every example payment would have hung. Amount triggers now use a **four-digit** ending that no realistic test amount hits by accident.

### By card token

| Token | Behaviour |
|---|---|
| `tok_approve` | `Success` + `00`; Advice sent once |
| `tok_decline_51` | `Success` + `51` "There was not enough money in the account."; Advice sent once |
| `tok_decline_05` | `Success` + `05` "Your bank declined this payment."; Advice once |
| `tok_retryable_91` | `Success` + `91` "The bank could not be reached. Please try again."; Advice once |
| `tok_duplicate_advice` | Approved; Advice delivered **3 times** |
| `tok_partial_auth` | Approved with `AuthAmount` = half of `Amount` (rounded down); the Advice carries the **requested** `Amount` |
| `tok_advice_first` | Approved; the Advice is sent and acknowledged **before** the synchronous response is returned (response held 2 s): out-of-order between the response and the notification |

### By amount (last four digits)

| Ending | Behaviour |
|---|---|
| `7777` | Record the payment as **approved**, then hold the response for `ACME_STUB_HANG_SECONDS`; **no Advice is sent** (simulates a lost notification, so only the reconciler can resolve it). The query returns `Approved`. |
| `7779` | Record the outcome the **token** decides, **send the Advice**, then hold the response for `ACME_STUB_HANG_SECONDS` (the synchronous response is lost, the Advice is not). With `tok_partial_auth` this is the "Advice only" case of DEC-15 (N-01). |
| `7778` | Hold for `ACME_STUB_HANG_SECONDS` and record **nothing** (the request never reached the acquirer). The query returns `404`. |
| `4290` | `429`, `Retry-After: 1` on the first call per `TransactionID`; normal approval after (retried inside the pipeline) |
| `4291` | `429`, `Retry-After: 1` on the first **4** calls per `TransactionID` (beyond the pipeline's 2 retries, so the client returns `NotSent` and the row is rescheduled); then approval (T-02) |
| `4292` | `429`, `Retry-After: 30` on the first call (client must not wait in the pipeline; C-05) |
| `5030` | `503` `E50` on every call |

Token and amount triggers combine: the amount decides the transport behaviour, the token decides the outcome. Amount triggers use `tok_approve` unless stated.

### Appendix A behaviour (always on)

| Behaviour | Rule |
|---|---|
| Authentication | `401 E02` without the correct bearer key |
| Validation | `400 E01` when a required field is missing |
| Replay | Same `TransactionID` within 24 h → the stored outcome is replayed, **with the same `ReconID`**, and **no new charge** is recorded |
| RRN | Reusing the first 12 characters of an `OrderNumber` under a different `TransactionID` → `409 E09` with the original `TransactionID` |
| Query | `GET /apirttq/query/Merchant/{merchantId}?TransactionID=…` returns the stored outcome; `Processing` while a hang is in progress for a `7777` payment; `404` when unknown |
| Advice | Basic auth; retried up to 3 times if our endpoint does not answer `200` |
| Transaction Status | HMAC-SHA256 over the exact body bytes, Base64, `x-signature`; camelCase; retried up to 3 times |
| Unknown fields | Every response and notification carries an extra field `StubVersion` (or `stubVersion`) to prove the client ignores unknown fields (ACME-05) |
| Rate limit | More than 20 requests in one second (payment and query combined) → `429 E29` with `Retry-After: 1` (N-22) |
| Stopped | When the `acme-stub` container is stopped, connections are refused: the "connection never opened" case of spec 02 §7 |

## 5. Stub demo-control endpoints

Not part of Acme's API; prefixed `/_stub`, no authentication.

| Endpoint | Purpose |
|---|---|
| `GET /_stub/transactions/{transactionId}` | Returns `200` with `{ transactionId, submissions, charged, outcome, reconId, adviceDeliveries }`; for an unknown ID, `200` with zero counts, `charged: false` and `outcome: null` (N-21). Records are **in memory** and lost when the stub restarts, so "nothing was sent" checks use our audit table instead (spec 04 AC-04). `submissions` counts every request received for that ID; `charged` is true once an approval was recorded, and a replay does not count a second charge (T-03); `adviceDeliveries` counts Advice POSTs sent. |
| `POST /_stub/transaction-status` | Body `{ "reference": "ZP0000000042", "type": "Refund", "amount": 500, "approved": true, "transactionUuid": null }`. `transactionUuid` is optional: omitted, a new one is generated; supplied, the same event is sent again, to demonstrate a redelivery (N-22). Sends a signed Transaction Status webhook for that RRN. `reference` is the value the app receives from `GET /payments/{id}` (T-07, Q-09). |
| `GET /health` | Health check (existing). |

## 6. Seed data (REQ-09, Q-07)

`SeedData` in the Migrator is readable at a glance and idempotent (keyed on natural IDs; re-running inserts nothing new).

### Sub-merchants (unchanged from setup)

`ZAP0004182` Cafe del Sol (Cape Town); the accented-name merchant; the long-name, long-city merchant.

### Customers and cards

One customer per token, so every scenario can be triggered through the public API. These **replace** the setup's four customers (`CUST-APPROVE`, `CUST-DECLINE`, `CUST-DUPLICATE`, `CUST-OUTOFORDER`), including the removed `tok_out_of_order` token (N-10):

| Customer | Token | Email |
|---|---|---|
| `cust-approve` | `tok_approve` | `approve@example.com` |
| `cust-decline` | `tok_decline_51` | `decline@example.com` |
| `cust-do-not-honour` | `tok_decline_05` | `donothonour@example.com` |
| `cust-retryable` | `tok_retryable_91` | `retryable@example.com` |
| `cust-duplicate-advice` | `tok_duplicate_advice` | `duplicate@example.com` |
| `cust-partial` | `tok_partial_auth` | `partial@example.com` |
| `cust-advice-first` | `tok_advice_first` | `advicefirst@example.com` |


### Historic payments (for the daily summary)

Settled payments dated **20 December 2026 (SAST)**, with full event histories. The Migrator's `SeedData` describes them as `HistoricPaymentSeed` records and passes each to `IHistoricPaymentSeederService.SeedAsync` (Application port). Its Infrastructure implementation writes the payment and its events through `PaymentProjectionUpdaterService` inside `ConcurrencyRetryHelper` (spec 05 §7), so projections are consistent and those `internal` types stay inside Infrastructure (N-05). Seeded payments have no outbox rows; `AppPaymentId`s start with `seed-`; an existing `AppPaymentId` is skipped.

| Payment | Sub-merchant | Events (SAST) | Expected status |
|---|---|---|---|
| `seed-001` | Cafe del Sol | Approved 1999 at 09:15 | `Approved` |
| `seed-002` | Cafe del Sol | Declined `51` at 10:02 | `Declined` |
| `seed-003` | Cafe del Sol | Approved 5000 at 12:30; Refunded 1500 at 16:00 | `PartiallyRefunded` |
| `seed-004` | Accented-name merchant | Approved 2500 at 13:45; Reversed 2500 at 13:50 | `Reversed` |
| `seed-005` | Accented-name merchant | Approved 3000 at 23:30 (21:30 UTC) | `Approved` (counts on the 20th) |
| `seed-006` | Long-name merchant | Approved 1000 of 2000 requested (partial) at 11:00 | `Approved`, authorised 1000 |

The Migrator calls `AddInfrastructure()` (without the Acme client) to obtain `IHistoricPaymentSeederService`.

## 7. Acceptance criteria

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | Every trigger in section 4 behaves as described, checked by stub-level tests calling the stub directly. | REQ-04 |
| AC-02 | Replaying a `TransactionID` returns the same outcome and `ReconID`; `/_stub/transactions/{id}` shows `submissions = 2`, `charged = true`, one charge. | ACME-07, T-03 |
| AC-03 | A `7777` payment returns no response within `ACME_STUB_HANG_SECONDS`; the query returns `Processing` during the hang and `Approved` after it; no Advice is sent. | ACME-12, ACME-13, T-01 |
| AC-04 | A `4291` payment returns `429` four times, then approves. | ACME-10, T-02 |
| AC-05 | `POST /_stub/transaction-status` with a `reference` sends a webhook to a **fake receiver** in the test; `HmacSignatureVerifierService` (Api) accepts its signature; sending again with the same `transactionUuid` repeats the identical body. | ACME-15, T-07 |
| AC-06 | For a `tok_advice_first` payment, the fake receiver gets the Advice before the stub returns the synchronous response. | ACME-18 |
| AC-09 | A `7779` + `tok_partial_auth` payment of 2000: the fake receiver gets an Advice with amount 2000; the response is held; the query returns `AuthAmount` 1000. | DEC-15 |
| AC-07 | After `docker compose up`, the seed data exists once; running the Migrator again adds nothing; the six historic payments have the expected statuses. | REQ-09 |
| AC-08 | `src/Acme.Stub/README.md` lists every trigger and control endpoint in this spec. | REQ-25 |

## 8. Tests

- **Stub tests** in `Zapper.Payments.IntegrationTests`: add a project reference to `Acme.Stub` and host it with `WebApplicationFactory<AcmeStubEntryPoint>` (a marker type avoids clashing with the Api's top-level `Program`). Webhooks go to a **fake receiver**: a minimal in-test web host that records each request's headers and raw body (spec 03's endpoints do not exist yet at this point) (N-13). AC-01 to AC-06 and AC-09, with `ACME_STUB_HANG_SECONDS = 5`.
- **Seed test:** run the Migrator twice against Testcontainers PostgreSQL; AC-07.

## 9. Implementation checklist

- [x] Stub configuration variables; update `docker-compose.yml` and `.env.example`
- [x] Replace the amount triggers with the four-digit endings; add the token triggers
- [x] Replay with stable `ReconID`; charge tracking; `/_stub/transactions/{id}`
- [x] `/_stub/transaction-status` by `reference`
- [x] `StubVersion` extra field on all responses and notifications
- [x] Update `src/Acme.Stub/README.md`
- [x] `IHistoricPaymentSeederService` (Application) and `HistoricPaymentSeederService` (Infrastructure); seed customers (replacing the old four) and historic payments
- [x] `AcmeStubEntryPoint`; project reference from `IntegrationTests` to `Acme.Stub`
- [x] Tests, REQ-tagged
- [x] Suggested commit message in `ai/commit-notes.md`
