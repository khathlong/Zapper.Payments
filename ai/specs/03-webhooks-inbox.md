# 03 — Acme webhooks and the inbox

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-15, REQ-16, REQ-20, REQ-21, REQ-22, REQ-23, REQ-28, ACME-05, ACME-14, ACME-15, ACME-16, ACME-18, DEC-03, DEC-07, DEC-08, DEC-13, DEC-15 |
| **Depends on** | 00-requirements, 04 (payments that have been sent), 05 (state machine), 07 (stub triggers) |
| **Implementation order** | 6th |
| **Last updated** | 2026-12-21 (revised after spec review and recheck) |

## 1. Purpose

Receive Acme's two kinds of notification safely, store each exactly once, acknowledge quickly, and apply it later. **The Api authenticates and stores; the Worker processes** (DEC-03). Acme resends only three times, so a notification must never be lost because processing failed.

## 2. Scope

**In scope:** both endpoints, authentication, inbox storage and deduplication, the inbox processor, mapping notifications to payment events, parking what cannot be applied.
**Out of scope:** combining events into a status (05).

## 3. Placement

| Piece | Project / folder |
|---|---|
| `WebhookEndpoints` | `Api/Endpoints` |
| `BasicAuthVerifierService`, `HmacSignatureVerifierService` (**existing**, with tests; extended for the previous password/secret) | `Api/Security` (C-02) |
| `IWebhookInboxService`, `WebhookSource`, `InboxReceipt` (`Stored`, `Duplicate`, `Parked`) | `Application/Notifications` |
| `WebhookInboxService` (stores; calls the key reader) | `Infrastructure/Notifications` |
| `AcmeNotificationKeyHelper` (reads the dedupe key from raw bytes) | `Infrastructure/Acme` (A-02) |
| Notification wire records: `PaymentAdviceNotification`, `TransactionStatusNotification` | `Infrastructure/Acme/Contracts` |
| `AcmeNotificationHelper` (wire record → `MappedNotification`) and `MappedNotification` (lookup key + domain `PaymentEvent` data) | `Infrastructure/Acme` (A-01) |
| `IInboxProcessorService`, `InboxBatchResult` | `Application/Notifications` |
| `InboxProcessorService` (claims rows, finds payments, applies events; never touches Acme types) | `Infrastructure/Notifications` |
| `InboxProcessingWorker` (rename of the existing Worker shell `InboxProcessorService`; Q-05) | `Worker` |

Everything that reads an Acme payload lives in `Infrastructure/Acme`, so `LayerTests.Only_the_Acme_namespace_uses_Acme_contracts` holds without change. The Api never reads payload fields; it passes raw bytes to `IWebhookInboxService`.

## 4. Endpoints

| Route | Caller | Authentication | Payload casing |
|---|---|---|---|
| `POST /webhooks/acme/advice` | Acme gateway (Payment Advice) | HTTP Basic | PascalCase |
| `POST /webhooks/acme/transaction-status` | Acme Switch (reversals, refunds) | `x-signature`: Base64 HMAC-SHA256 | camelCase |

Both: body limit 64 KB; no OpenAPI request model (the body is read raw).

### 4.1 Receiving flow

1. **Read the raw body into a `byte[]`** before anything else (ACME-15).
2. **Authenticate** (Api):
   - Advice: `BasicAuthVerifierService` checks the username and the current **or previous password** with `CryptographicOperations.FixedTimeEquals` (DEC-07; there is one username and a previous password, C-08).
   - Transaction Status: `HmacSignatureVerifierService` computes HMAC-SHA256 over the exact bytes with the current **or previous** secret, and compares with the Base64-decoded `x-signature` using `FixedTimeEquals`.
   - Failure → `401` ProblemDetails; increment `webhooks.auth_failures` (tag `endpoint`); `Warning` log with the remote address only. Nothing is stored.
3. **Store** via `IWebhookInboxService.StoreAsync(source, rawBody, traceParent, ct)`. Inside Infrastructure:
   - Body not valid UTF-8, or contains NUL → store `Parked` with `BodyEncoding = base64`, `DedupeKey = unreadable:{SHA-256 of bytes}`, `ParkedReason = unreadable-body` (G-20).
   - `AcmeNotificationKeyHelper` reads the dedupe key with `JsonDocument` (Advice: `TransactionID|RequestType|ResponseCode|SystemsTraceAuditNumber`; Transaction Status: `transactionUUID`). Only **`TransactionID`** (Advice) and **`transactionUUID`** (Transaction Status) are required; any other key field that is missing contributes an empty segment, so the row is stored and mapping rule 3 in §5.2 can flag it (N-17). Not valid JSON, or a required field missing → store `Parked`, `DedupeKey = unparseable:{SHA-256}`, `ParkedReason = unparseable`.
   - Keys over 150 characters are stored as `h:` + SHA-256 hex (G-16).
   - `INSERT … ON CONFLICT (source, dedupe_key) DO NOTHING` → `Stored` or `Duplicate`.
4. **Return `200`** with an empty body for `Stored`, `Duplicate` and `Parked`, **only after the insert has committed** (DEC-03; ACME-14, ACME-15). If the database is unavailable, return `503` so Acme retries.

The endpoint does one insert; target p95 under 50 ms.

## 5. Inbox processing (Worker → `IInboxProcessorService`)

`InboxProcessingWorker` calls `ProcessBatchAsync` every 1 s, immediately again if the batch was full, and stops claiming when shutdown starts.

### 5.1 Claiming

```sql
SELECT … FROM inbox_messages
WHERE status = 'Pending' AND available_at <= @now
  AND (locked_until IS NULL OR locked_until < @now)
ORDER BY received_at
LIMIT 20
FOR UPDATE SKIP LOCKED;
```

Set `LockedBy` and `LockedUntil = now + 60 s`, commit. Process each row in its own `ConcurrencyRetryHelper` unit (spec 05 §7). Restore the stored `TraceParent` as the parent span (DEC-13).

### 5.2 Processing one row

1. `AcmeNotificationHelper` deserialises the payload (unknown fields ignored, ACME-05) and returns a `MappedNotification`: how to find the payment, and the event data.
2. **Find the payment:** Advice → `TransactionId == TransactionID`; Transaction Status → `OrderNumber == rrn` (the RRN is our whole 12-character `OrderNumber`).
3. **Checks before applying:**
   - Advice `MerchantID` ≠ `ACME_MERCHANT_ID` → park, `merchant-mismatch`; nothing applied (DEC-08).
   - `CurrencyCode` present and ≠ the payment's → append `Anomaly` (`currency-mismatch`) instead of the mapped event.
4. **Mapping** (`AcmeNotificationHelper`), evaluated **top to bottom, first match wins**; anything unmatched becomes an `Anomaly` (G-12):

**Payment Advice** (event key `advice:{dedupe key}`)

| # | Condition | Event |
|---|---|---|
| 1 | `RequestType` is not `Payment` | `Anomaly` (`unexpected-request-type`) |
| 2 | `TransactionStatus` is not `Success` or `Failure` | `Anomaly` (`unexpected-status`) |
| 3 | `ResponseCode` missing or empty | `Anomaly` (`missing-response-code`) |
| 4 | `ResponseCode == "00"` | `Approved`, `Amount` = Advice `Amount` (the **requested** amount; `AuthorisedAmount` left null, Q-02), `AuthCode`, `ReconId`, `ResponseSource`; **no** `ClientMessage` (Advice has none) |
| 5 | otherwise | `Declined`, `ResponseCode`, `ResponseSource` |

**Transaction Status** (event key `status:{transactionUUID}`)

| # | Condition | Event |
|---|---|---|
| 1 | `transactionType` is not `Reversal` or `Refund` | `Anomaly` (`unexpected-transaction-type`) |
| 2 | `transactionAmount` missing, zero or negative | `Anomaly` (`invalid-adjustment-amount`) (G-08) |
| 3 | `isApproved` is `true` and `txResultCode == "00"` | `Reversed` or `Refunded`, `Amount` = `transactionAmount` |
| 4 | otherwise | `ReversalNotApplied` or `RefundNotApplied`, `Amount` = `transactionAmount` |

   Common fields: `Source` = `PaymentAdvice` or `TransactionStatus`; `OccurredAt` = Acme's SAST time converted to UTC (receive time if absent); descriptive values truncated to their column lengths (G-16).
5. **Apply** in the same unit: `PaymentProjectionUpdaterService.ApplyAsync(payment, [event])`; mark the inbox row `Processed`; clear the lock; `SaveChangesAsync`. The event and the inbox status commit together (spec 05 §7).

### 5.3 When the payment is not found

A notification can arrive before the payment exists or before its row is committed. Reschedule with backoff (`AvailableAt` = now + 5 s, 15 s, 1 min, 5 min, 15 min, then hourly; `NotFoundAttempts++`), release the lock. When **`now − ReceivedAt > 24 h`**, park with `payment-not-found` and log `Error` (G-19).

### 5.4 Failures

Unexpected exception: roll back, `FailureCount++`, set `LastError` (type and message, no payload), same backoff. After **10 failures** (counted separately from not-found attempts, G-19), park with `processing-failed`. Parked rows are kept and never deleted.

### 5.5 Known limitation (G-17)

Acme resends a notification only three times. If our database is down for the whole resend window, a refund or reversal is lost, and the reconciler cannot recover it because it only queries unresolved payments. SOLUTION.md records this and the recovery path: compare against Acme's settlement file using `ReconID`, and in production ask Acme for a longer resend policy or a notification replay endpoint.

## 6. Data changes

| Table | Change |
|---|---|
| `inbox_messages` | Rename the existing `Attempts` to `NotFoundAttempts` (N-18) |
| `inbox_messages` | Add `AvailableAt` (timestamptz, default now), `LockedBy` (varchar 100), `LockedUntil` (timestamptz), `ParkedReason` (varchar 100), `FailureCount` (int, default 0), `BodyEncoding` (varchar 10, default `utf8`) |
| `inbox_messages` | Partial index on `(available_at)` where `status = 'Pending'` |

One migration: `AddInboxProcessingFields`.

**Configuration (F-06):** add `ACME_ADVICE_PASSWORD_PREVIOUS` and `ACME_WEBHOOK_SECRET_PREVIOUS` (empty by default) to `.env.example` and to the `api` service in `docker-compose.yml`.

## 7. Observability

- Spans `webhooks.receive` (tags `webhook.source`, `webhook.result`) and `inbox.process` (tags `payment.id`, `event.type`).
- Counters `webhooks.received` (tags `source`, `result`), `webhooks.auth_failures`, `inbox.processed` (tags `source`, `outcome`).
- Gauges `inbox.backlog.age` and `inbox.parked`.
- Never log the raw body, the `Authorization` header or the signature.

## 8. Acceptance criteria

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | A valid Advice with correct Basic credentials is stored, and `200` is returned only after the row exists in `inbox_messages`. | ACME-14, DEC-03 |
| AC-02 | An Advice with missing or wrong credentials returns `401` and nothing is stored. | ACME-14 |
| AC-03 | The Appendix A worked example (secret, single-line body, header) verifies; the same body with one byte changed returns `401`. | ACME-15 |
| AC-04 | A body signed with the previous webhook secret verifies while `ACME_WEBHOOK_SECRET_PREVIOUS` is set; an Advice with the previous password is accepted while `ACME_ADVICE_PASSWORD_PREVIOUS` is set. | DEC-07 |
| AC-05 | The same Advice delivered three times results in one inbox row, one payment event and `200` each time. | REQ-20 |
| AC-06 | Out of order: a payment with the hang-and-no-Advice trigger (amount 17777, spec 07) becomes `Unknown`; a full refund of 17777 is triggered while it is `Unknown`; the payment stays `Processing` to the app; when the reconciler resolves the approval, the payment becomes **`Refunded`**. | REQ-21, REQ-23, T-06, T-08 |
| AC-07 | A reversal for an approved payment results in `Reversed`. | REQ-22 |
| AC-08 | A refund with `isApproved: false` is recorded as `RefundNotApplied` and does not change the status. | ACME-16 |
| AC-09 | An Advice for a different `MerchantID` is parked and not applied. | DEC-08 |
| AC-10 | A notification whose payment does not exist yet is retried and applied once the payment exists. | REQ-21 |
| AC-11 | An authenticated but malformed body, or one that is not valid UTF-8, is parked and `200` returned. An Advice with a missing `ResponseCode` is stored, not parked, and becomes an `Anomaly` (`missing-response-code`). | ACME-14, G-20, N-17 |
| AC-12 | A payload with unknown extra fields processes normally. | ACME-05 |
| AC-13 | Two inbox processors running at once never apply the same row twice. | REQ-16 |
| AC-14 | A partially authorised payment (`tok_partial_auth`, authorised 1000 of 2000) keeps `authorisedAmount = 1000` after its Advice (amount 2000) is processed. An Advice processed **before** any synchronous or query result leaves `authorisedAmount` null (spec 05 §6.4). | ACME-17, DEC-15 |
| AC-15 | A declined payment keeps its cardholder message after its Advice is processed. | G-02 |
| AC-16 | For every processed notification, the inbox row keeps the raw body, source, dedupe key, receive and process times, and the payment has the matching event. | REQ-28, REQ-15 |
| AC-17 | The processing span of a notification is a child of the trace stored with its inbox row. | DEC-13 |
| AC-18 | A refund with `transactionAmount` 0 is recorded as an `Anomaly` and does not change any totals. | G-08 |

## 9. Tests

- **Unit:** the existing verifier tests extended (worked example mandatory; previous password and secret); `AcmeNotificationKeyHelper`; every row of both mapping tables in 5.2.
- **Integration (Testcontainers + stub):** AC-01 to AC-18, using `tok_duplicate_advice`, `tok_partial_auth`, the hang trigger and `POST /_stub/transaction-status` (by `reference`). AC-13 runs two processors on the same rows.

## 10. Resolved decisions

Decided by the user on 2026-12-21.

| Question | Decision |
|---|---|
| Notification for an unknown payment | Retried for 24 h from receipt, then parked. |
| Viewing parked notifications | No endpoint; listed as a next step. |
| Existing class names (Q-05) | Keep `BasicAuthVerifierService` and `HmacSignatureVerifierService` in `Api/Security`; rename the Worker shell to `InboxProcessingWorker`. |

## 11. Implementation checklist

- [x] Notification wire records; `AcmeNotificationKeyHelper`, `AcmeNotificationHelper`, `MappedNotification` in `Infrastructure/Acme`
- [x] Extend `BasicAuthVerifierService` and `HmacSignatureVerifierService` for previous values
- [x] `WebhookEndpoints` in `MapApi()` with body limit
- [x] `IWebhookInboxService` + `WebhookInboxService`
- [x] Migration `AddInboxProcessingFields`
- [x] `IInboxProcessorService` + `InboxProcessorService`
- [x] Rename the Worker shell to `InboxProcessingWorker` and register it in `AddWorker()`
- [x] `.env.example` and `docker-compose.yml`: previous password and secret
- [x] Telemetry
- [x] Unit and integration tests, REQ-tagged
- [x] Suggested commit message in `ai/commit-notes.md`
