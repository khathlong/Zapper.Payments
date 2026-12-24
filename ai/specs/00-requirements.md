# 00 — Requirements

| | |
|---|---|
| **Status** | Done |
| **Source** | Zapper Team Lead Technical Vetting Assignment (brief + Appendix A, Acme Pay API v2) |
| **Last updated** | 2026-12-21 (revised after spec review) |

This file extracts every requirement from the brief and gives it a stable ID. Specs reference these IDs, and tests carry them as `[Property("Req", "REQ-xx")]`. Three kinds of ID are used:

- **`REQ-xx`**: stated in the brief.
- **`ACME-xx`**: Acme behaviour from Appendix A that the integration must honour.
- **`DEC-xx`**: our own design decisions, not asked for by the brief but adopted on purpose. These are traceable too, so a reviewer can tell what was required from what we chose.

The brief is the source of truth. If this file and the brief disagree, the brief wins and this file is corrected.

## Spec map and implementation order

Specs are numbered by topic and **implemented in dependency order**:

| Order | Spec | Why this position |
|---|---|---|
| 1 | 05 — Payment state machine | Outcome types, event keys, `PaymentProjectionUpdaterService` and the write pattern every other spec uses |
| 2 | 01 — Payment submission and status query | Creates payments and outbox rows through the updater |
| 3 | 07 — Acme stub scenarios and seed data | The deterministic triggers that the tests of 02, 04 and 03 rely on; seeded customers and payments |
| 4 | 02 — Acme client | Turns Acme responses into the outcome types from 05; tested against the 07 triggers |
| 5 | 04 — Outbox dispatch and reconciler | Joins 01 and 02: sends payments and resolves unknowns |
| 6 | 03 — Acme webhooks and the inbox | Needs sent payments (04) and the state machine (05) |
| 7 | 06 — Daily summary | Reports on data produced by all of the above |
| 8 | 08 — Demo script | Demonstrates REQ-17 to REQ-24 end to end |

README.md and SOLUTION.md are written after spec 08.

### How requirements without an acceptance criterion are verified

IDs marked **Setup**, **Docs** or **Video** cannot have an automated acceptance criterion. Their **Covered by** entry includes a "verified by" note saying how each is checked instead (V-02).

---

## 1. Technology and integration

| ID | Requirement | Covered by |
|---|---|---|
| REQ-01 | Use C# / .NET. The brief says .NET 8; we use .NET 11 / C# 15, **C#8 is out of support** (ADR-001). | Setup · verified by `global.json` and `Directory.Build.props` |
| REQ-02 | Use a SQL database (we use PostgreSQL). | Setup · verified by `docker-compose.yml` and migrations |
| REQ-03 | Containerised setup that could reasonably be deployed to AWS; must run locally. | Setup · verified by `docker compose up --build --wait` and spec 08 AC-01 |
| REQ-04 | Build an Acme stub that behaves according to Appendix A, and configure the service to use it. | 07 |
| REQ-05 | Configuration comes from the environment. | Setup · verified by options validation on start (a missing variable stops the service) and no `appsettings*.json` |
| REQ-06 | Outbound calls to Acme behave appropriately under concurrent use and do not degrade the service. | 02, 04 |
| REQ-07 | Enough logging and diagnostics to troubleshoot the integration locally. | 01–06 (Observability sections) · verified in the final review by tracing one payment through logs and the audit table |
| REQ-08 | Tests where they provide useful coverage. | 01–08 · verified by CI (`dotnet test`) and REQ-tagged tests |
| REQ-09 | A small seed script or routine with a few sub-merchants, stored cards and payments. | 07 |
| REQ-10 | Store sub-merchants: Zapper identifier, trading name, city, region, country, MCC. | Setup · verified by the `InitialCreate` migration and seed |
| REQ-11 | Store stored cards: Acme token, owning customer, customer email. | Setup · verified by the `InitialCreate` migration and seed |

## 2. Task 1: Payment processing and notifications

| ID | Requirement | Covered by |
|---|---|---|
| REQ-12 | The app can request a payment with customer ID, sub-merchant ID, amount and the app's own payment ID. | 01 |
| REQ-13 | The service uses its customer and sub-merchant records to build the Acme request, submits it, and keeps a local record. | 01, 02, 04 |
| REQ-14 | The app can query the current state of a payment. | 01 |
| REQ-15 | The service processes Acme notifications and keeps local payment state up to date. | 03, 05 |
| REQ-16 | Duplicate or out-of-order notifications do not create duplicated or conflicting records. | 03, 05 |
| REQ-17 | Demonstrate: a payment approved by the acquirer. | 04, 05, 08 |
| REQ-18 | Demonstrate: a payment declined by the acquirer. | 04, 05, 08 |
| REQ-19 | Demonstrate: the same payment submitted twice with the same app payment ID. | 01, 08 |
| REQ-20 | Demonstrate: notifications delivered more than once. | 03, 05, 08 |
| REQ-21 | Demonstrate: notifications arriving out of order. | 03, 05, 08 |
| REQ-22 | Demonstrate: a payment reversed after being approved. | 03, 05, 08 |
| REQ-23 | Demonstrate: a payment refunded after being approved. | 03, 05, 08 |
| REQ-24 | Demonstrate: Acme does not respond before the request times out. | 02, 04, 08 |
| REQ-25 | Document assumptions in SOLUTION.md, including the Acme behaviours simulated by the stub. | 07 (stub catalogue), Docs · verified in the final review |

## 3. Task 2: Data model and daily reporting

| ID | Requirement | Covered by |
|---|---|---|
| REQ-26 | Schema stores payments. | 01 |
| REQ-27 | Schema stores changes to a payment throughout its lifecycle. | 05 |
| REQ-28 | Schema stores notification information. | 03 |
| REQ-29 | Schema stores enough audit information to investigate Acme interactions. | 02 |
| REQ-30 | Daily summary for a given date, grouped by sub-merchant and currency: count and total value of approved payments, declined payments, reversals and refunds. | 06 |
| REQ-31 | The summary is exposed through an API endpoint or a runnable SQL query (we provide both). | 06 |
| REQ-32 | SOLUTION.md explains data model choices, trade-offs and expected schema evolution. | Docs · verified in the final review against this row |

## 4. Task 3: AWS readiness and operability

| ID | Requirement | Covered by |
|---|---|---|
| REQ-33 | Containerise the application with clear local run instructions. | Setup, 08, README · verified by spec 08 AC-01 |
| REQ-34 | SOLUTION.md covers: running on AWS, configuration and secrets, scaling, graceful shutdown with work in flight, and logs/metrics/diagnostics. | 04, Docs |

## 5. Task 4: AI-assisted development

| ID | Requirement | Covered by |
|---|---|---|
| REQ-35 | SOLUTION.md lists the AI tools used and what they were used for. | Docs · verified in the final review against this row |
| REQ-36 | SOLUTION.md describes the workflow: context given, task breakdown, what was delegated, what was done by hand, how AI output was reviewed and iterated, what would change next time. | Docs · verified in the final review against this row |
| REQ-37 | AI configuration files in their tool's expected locations; shareable rules, commands and skills committed; other AI artefacts in `ai/`. | Setup, Skills · verified in the final review |
| REQ-38 | Exported sessions in which the Acme client was built, with personal information removed. | 02 · verified by files in `ai/sessions/` |
| REQ-39 | SOLUTION.md explains how AI-generated work was validated: what was checked, rejected or rewritten. | Docs · verified in the final review against this row |

## 6. Deliverables

| ID | Requirement | Covered by |
|---|---|---|
| REQ-40 | One GitHub repository with all source, README.md (local run instructions) and SOLUTION.md. | Docs · verified in the final review against this row |
| REQ-41 | A 5–10 minute video walkthrough: architecture, key decisions and trade-offs, notable implementation. | Video · verified by the link at the top of README.md |

## 7. Out of scope (stated by the brief)

Authentication for callers of our API · pagination · batch operations · infrastructure as code · load testing · deployment to AWS.

---

## 8. Acme behaviour to honour (Appendix A)

| ID | Behaviour | Covered by |
|---|---|---|
| ACME-01 | Every request carries `Authorization: Bearer <ACME_API_KEY>`; `MerchantID` (GUID) is in every request body. | 02 |
| ACME-02 | Every request and response uses the `MessageHeader` envelope. Our `MessageID` is unique per message; Acme returns its own `MessageID`. `Channel` is `App`. | 02 |
| ACME-03 | `Amount` is a `long` in minor units. `CurrencyCode` is optional (Acme defaults to ZAR); we always send it. | 02 |
| ACME-04 | `TransactionDateTime` / `MessageDateTime` are ISO 8601 without offset, in SAST (UTC+02:00), millisecond precision. | 02 |
| ACME-05 | Acme adds response and notification fields without notice; unknown fields must be accepted. | 02, 03 |
| ACME-06 | `TransactionStatus` reports what the gateway did, not the bank's decision. The outcome is `ResponseDetail.Code`; `00` is approved. | 02, 05 |
| ACME-07 | `TransactionID` identifies one attempt. Acme stores the outcome for 24 hours and replays it if the request is repeated. | 02, 04 |
| ACME-08 | `OrderNumber` is alphanumeric; its first 12 characters form the Retrieval Reference Number (RRN), unique across the account. A reused RRN returns `409 E09` carrying the `TransactionID` that already holds it. | 01, 02, 04 |
| ACME-09 | Facilitator fields are required: `SubMerchantID` (max 15), `MerchantCategoryCode` (4), `CardAcceptorName` (fixed 40, space-padded, positional). FNB format: positions 1–23 `Facilitator*SubMerchant`, asterisk only at 4, 8 or 13; 24–36 city (max 13); 37–38 first two characters of region; 39–40 country. | 02 |
| ACME-10 | Error responses: `400 E01`, `401 E02`, `409 E09`, `429 E29` (over 20 rps; `Retry-After` gives seconds), `500/502/503/504 E50`. Errors use the same envelope. | 02, 04 |
| ACME-11 | Most requests answer in under 400 ms; an unresponsive issuer can hold a request for up to 30 s. Acme closes connections idle for 60 s. | 02 |
| ACME-12 | A timed-out request may or may not have reached the acquirer. Do not resubmit under a new `TransactionID`; use the Real Time Transaction Query. | 04 |
| ACME-13 | Transaction query (`GET /apirttq/query/Merchant/{MerchantID}?TransactionID=…`) returns the same `PaymentResponse`; `Processing` with an empty `AuthCode` means accepted but unresolved; `404` means no match. | 02, 04 |
| ACME-14 | Payment Advice: Acme POSTs on outcome, authenticated with HTTP Basic credentials; must be rejected without them. Must answer `200`; otherwise Acme resends three times. `RequestType` is `Authorize`, `Capture` or `Payment`; `TransactionStatus` is `Success`, `Failure` or `Other`. | 03 |
| ACME-15 | Transaction Status webhook (reversals and refunds), from Acme Switch: `x-signature` is Base64 HMAC-SHA256 of the exact body bytes, keyed with `ACME_WEBHOOK_SECRET`. Must answer `200`; otherwise resent three times. Payload is camelCase. | 03 |
| ACME-16 | Reversals and refunds can arrive days after approval, reference the payment by `rrn`, and carry their own amount (a partial refund is less than the payment). `txResultCode` `00` and `isApproved: true` mean the switch applied the event. | 03, 05, 06 |
| ACME-17 | `AuthAmount` can be less than `Amount` (partial authorisation). | 02, 05, 06 |
| ACME-18 | Notifications may be delivered more than once and out of order. | 03, 05 |

---

## 9. Our design decisions

| ID | Decision | Covered by |
|---|---|---|
| DEC-01 | App submissions are accepted with `202` and processed asynchronously through a transactional outbox; the app polls for the result. (ADR-002) | 01, 04 |
| DEC-02 | Payment state is derived from an append-only event log, never overwritten from a single message. (ADR-003) | 05 |
| DEC-03 | Inbound notifications are authenticated, stored in an inbox and acknowledged before processing. | 03 |
| DEC-04 | **Never charge late:** nothing is submitted to Acme after `PAYMENT_SUBMISSION_EXPIRY_SECONDS`. A payment never sent is failed; one that may have reached Acme is resolved by query only, never resubmitted. | 04 |
| DEC-05 | Anomalies (refund above the authorised amount, refund or reversal on a declined payment, conflicting outcomes) flag the payment for attention instead of throwing. | 05 |
| DEC-06 | Same `AppPaymentId` with a different request body is rejected with `409`. | 01 |
| DEC-07 | Webhook credentials and secrets accept a current and a previous value, so rotation never drops notifications. | 03 |
| DEC-08 | Payment Advice whose `MerchantID` does not match ours is not applied. | 03 |
| DEC-09 | All Acme calls (submissions and queries) share one rate limiter; only the Worker calls Acme. One Worker runs; the limit is per instance (20 ÷ N when scaled). (ADR-005) | 02, 04 |
| DEC-10 | The daily summary uses the SAST calendar day and counts each event on the date it occurred. (ADR-004) | 06 |
| DEC-11 | Each customer has exactly one active stored card (the app request names a customer, not a card). | 01 |
| DEC-12 | The app request carries no currency; all payments are ZAR, sent explicitly. | 01 |
| DEC-13 | The trace context is stored on outbox and inbox rows so a payment's trace survives asynchronous hops. | 03, 04 |
| DEC-14 | A declined payment tells the app whether retrying makes sense (`91` retryable; `05`, `51`, `54` not). | 05 |
| DEC-15 | The Payment Advice `Amount` is the requested amount; the authorised amount comes **only** from the synchronous response or the transaction query. Until one of them arrives, the authorised amount is unconfirmed: the app sees it empty, the reconciler queries for it, and the daily summary treats the payment as unresolved. | 03, 04, 05, 06 |
| DEC-16 | A payment's status follows event precedence (Advice > Reconciler > Synchronous); each descriptive field comes from the highest-ranked event that has a value. | 05 |
| DEC-17 | The app receives the payment's `reference` (the RRN), for support and statements. | 01 |
| DEC-18 | A call to Acme returns "not sent" only if **no attempt within it** could have reached Acme; otherwise its outcome is unknown and the reconciler settles it. | 02, 04 |
