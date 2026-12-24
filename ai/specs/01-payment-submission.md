# 01 — Payment submission and status query

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-12, REQ-13, REQ-14, REQ-19, REQ-26, ACME-07, ACME-08, DEC-01, DEC-06, DEC-11, DEC-12, DEC-13, DEC-17 |
| **Depends on** | 00-requirements, 05 (`ConcurrencyRetryHelper`, `PaymentProjectionUpdaterService`, event keys) |
| **Used by** | 04 (outbox dispatch), 07 (seed data) |
| **Implementation order** | 2nd |
| **Last updated** | 2026-12-21 (revised after spec review and recheck) |

## 1. Purpose

Let the Zapper app submit a payment and later ask for its status. Submission is **idempotent** on the app's payment ID and **never calls Acme**: it records the payment, its first event and an outbox row in one transaction and returns `202 Accepted` (DEC-01, ADR-002). The Worker sends it (spec 04).

## 2. Scope

**In scope:** `POST /payments`, `GET /payments/{appPaymentId}`, validation, idempotency, payment and outbox creation, the app-facing response.
**Out of scope:** sending to Acme (04), applying outcomes (05), caller authentication (out of scope per the brief).

## 3. Placement

| Piece | Project / folder |
|---|---|
| `SubmitPaymentRequest`, `PaymentResponse`, `PaymentStatusView` | `Application/Payments/{Models,Enums}` (**replace** the existing shells) |
| `IPaymentSubmissionService`, `IPaymentQueryService`, `SubmissionResult` | `Application/Payments/{Interfaces,Models}` |
| `PaymentNotFoundException`, `DuplicatePaymentConflictException`, `UnknownCustomerException`, `UnknownSubMerchantException` | `Application/Common/Exceptions` (beside `ConcurrencyConflictException`) |
| `ProblemTypes` (constant URIs) | `Application/Common/Constants` |
| `PaymentSubmissionService`, `PaymentQueryService`, `RequestHashHelper` | `Infrastructure/Payments` |
| `PaymentEndpoints` | `Api/Endpoints` |
| Exception → ProblemDetails mapping | `Api/ErrorHandling` |

## 4. Contracts

### `POST /payments`

```json
{
  "appPaymentId": "app-7f3c9e1a",
  "customerId": "cust-001",
  "subMerchantId": "ZAP0004182",
  "amount": 1999
}
```

| Field | Rules |
|---|---|
| `appPaymentId` | Required, 1–64 characters, `[A-Za-z0-9_-]` |
| `customerId` | Required, 1–50 characters, `[A-Za-z0-9_-]` |
| `subMerchantId` | Required, 1–15 characters, `[A-Za-z0-9]` |
| `amount` | Required, `long` minor units, `> 0` and `≤ 100_000_000` (R1,000,000) |

There is **no currency field**; the existing shell's `CurrencyCode` is removed, and an unknown `currencyCode` property in a request is **ignored** like any other unknown property. Every payment is ZAR (DEC-12).

### Responses

| Situation | Status | Headers | Body |
|---|---|---|---|
| New payment accepted | `202 Accepted` | `Location: /payments/{appPaymentId}`, `Retry-After: 1` | `PaymentResponse` |
| Same `appPaymentId`, same request | `200 OK` | `Location`; `Retry-After: 1` while `Processing` | Current `PaymentResponse` |
| Same `appPaymentId`, different request | `409 Conflict` | | ProblemDetails, `type` = `ProblemTypes.IdempotencyConflict` |
| Validation failure | `400 Bad Request` | | ValidationProblemDetails |
| Unknown customer, or no active card | `422` | | ProblemDetails, `type` = `ProblemTypes.UnknownCustomer` |
| Unknown sub-merchant | `422` | | ProblemDetails, `type` = `ProblemTypes.UnknownSubMerchant` |

`ProblemTypes` holds full URIs so tests can assert them exactly (T-10):

| Constant | URI |
|---|---|
| `IdempotencyConflict` | `https://zapper.example/problems/idempotency-conflict` |
| `UnknownCustomer` | `https://zapper.example/problems/unknown-customer` |
| `UnknownSubMerchant` | `https://zapper.example/problems/unknown-sub-merchant` |
| `PaymentNotFound` | `https://zapper.example/problems/payment-not-found` |
| `ConcurrencyConflict` | `https://zapper.example/problems/concurrency-conflict` |

### `GET /payments/{appPaymentId}`

`200 OK` with `PaymentResponse`; `Retry-After: 2` while the status is `Processing`. `404` ProblemDetails (`PaymentNotFound`) if not found.

### `PaymentResponse`

```json
{
  "appPaymentId": "app-7f3c9e1a",
  "reference": "ZP0000000042",
  "status": "Approved",
  "amount": 1999,
  "authorisedAmount": 1999,
  "refundedAmount": 0,
  "currencyCode": "ZAR",
  "message": "Approved.",
  "retryable": false,
  "createdAt": "2026-12-21T10:15:00.123Z",
  "updatedAt": "2026-12-21T10:15:01.004Z"
}
```

- `reference` is the `OrderNumber`, whose 12 characters are the Retrieval Reference Number printed on statements. Support staff need it, and the stub's demo control uses it (Q-09).
- `message` is Acme's cardholder-safe `ClientMessage`; never Acme's internal description or response code. For `Failed` without an Acme message: "We could not process that payment. Please try again."
- `retryable` comes from spec 05 (DEC-14).
- `authorisedAmount` is `null` until the bank's authorised amount is confirmed by the synchronous response or the transaction query. An `Approved` payment can briefly show `null` when only the Advice has arrived (DEC-15).
- The attention flag and the response code are **not** exposed (the existing shell's `ResponseCode` is removed).

App-facing status (`PaymentStatusView`):

| Internal `PaymentStatus` | App sees |
|---|---|
| `Pending`, `Submitted`, `Unknown` | `Processing` |
| `Approved` | `Approved` |
| `Declined` | `Declined` |
| `Failed` | `Failed` |
| `Reversed` | `Reversed` |
| `PartiallyRefunded` | `PartiallyRefunded` |
| `Refunded` | `Refunded` |

## 5. Behaviour

### 5.1 Submission (`PaymentSubmissionService.SubmitAsync`)

1. Compute `RequestHash` = lowercase SHA-256 hex of the JSON array `[customerId, subMerchantId, amount, "ZAR"]` (`RequestHashHelper`). A JSON array cannot be confused by separator characters (G-18).
2. Look up an existing payment by `AppPaymentId` (`AsNoTracking`). If found: same hash → return it (`200`); different hash → `DuplicatePaymentConflictException` (`409`).
3. Load the sub-merchant and the customer's **active** stored card (DEC-11). Missing → `422`.
4. Inside `ConcurrencyRetryHelper.ExecuteAsync` (spec 05 §7), in one transaction:
   - Generate `TransactionId` (`Guid.CreateVersion7()`, string) and `OrderNumber` (`ZP` + 10 digits from `order_number_seq`). **Both are stored now and never regenerated** (ACME-07, ACME-08).
   - Insert the `Payment`: `Status = Pending`, `StoredCardId`, `Amount`, `CurrencyCode = "ZAR"`, `ExpiresAt = now + PAYMENT_SUBMISSION_EXPIRY_SECONDS`.
   - Insert the `OutboxMessage`: `Type = SubmitPayment`, `Payload = {"paymentId": "…"}`, `AvailableAt = now`, `ExpiresAt = Payment.ExpiresAt`, `TraceParent = Activity.Current?.Id` (DEC-13).
   - `PaymentProjectionUpdaterService.ApplyAsync(payment, [Created event], ct)` (key `created`).
   - `SaveChangesAsync`.
5. **Concurrent duplicate:** if `SaveChangesAsync` fails with a unique violation on `app_payment_id` (Postgres `23505`), the transaction rolls back. Outside the retry, reload the winning payment and continue at step 2. Exactly one payment, one `Created` event and one outbox row exist.
6. Return `202`.

The Acme request is **not** stored in the outbox payload; spec 04 builds it at send time from the payment, its stored card and its sub-merchant. `StoredCardId` on the payment fixes which card is charged even if the customer's active card changes before sending.

### 5.2 Query (`PaymentQueryService.GetAsync`)

Read the payment projection (`AsNoTracking`, no event replay) and map to `PaymentResponse`.

## 6. Data changes

| Table | Change | Why |
|---|---|---|
| `payments` | Add `StoredCardId` (uuid, FK → `stored_cards`, not null) | Fix the card at submission |

One migration: `AddStoredCardToPayment`, generated after `AddStateMachineFields`. A required foreign key is safe because `payments` is empty until this spec; seed payments arrive in spec 07.

## 7. Observability

- Log scope: `AppPaymentId`, then `TransactionId` and `OrderNumber` once known.
- Logs: `Information` on accepted and on idempotent replay; `Warning` on idempotency conflict (no body logged).
- Span `payments.submit` with tags `payment.app_id`, `payment.idempotent_replay`.
- Counter `payments.submitted` (tag `result`: `accepted`, `replayed`, `conflict`, `rejected`).

## 8. Acceptance criteria

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | Given a known customer with an active card and a known sub-merchant, when the app submits a valid payment, then `202` is returned with `Location`, **no call is made to Acme during the request**, the payment is `Pending`, and exactly one `Created` event and one outbox row exist. | REQ-12, REQ-13, DEC-01 |
| AC-02 | Given an existing payment, when the same request is submitted again, then `200` is returned with the same payment and nothing new is created. | REQ-19 |
| AC-03 | Given an existing payment, when the same `appPaymentId` arrives with a different amount, then `409` with `type` `https://zapper.example/problems/idempotency-conflict`, and nothing changes. | DEC-06 |
| AC-04 | When 10 identical submissions are sent concurrently, exactly one payment, one `Created` event and one outbox row exist, and every response is `202` or `200` for the same payment. | REQ-19 |
| AC-05 | Unknown customer, customer without an active card, or unknown sub-merchant → `422` with the matching `type`, and nothing is stored. | REQ-13, DEC-11 |
| AC-06 | Invalid input (missing field, amount ≤ 0 or above 100,000,000, disallowed characters) → `400` listing each field. | REQ-12 |
| AC-07 | A payment can be queried; `200` with the app-facing status and `reference`; `Retry-After` only while `Processing`. | REQ-14, DEC-17 |
| AC-08 | Unknown `appPaymentId` → `404` with `type` `https://zapper.example/problems/payment-not-found`. | REQ-14 |
| AC-09 | `TransactionId` and `OrderNumber` are set at creation; `OrderNumber` is 12 alphanumeric characters, unique, and returned as `reference`. | ACME-07, ACME-08, DEC-17 |
| AC-10 | The outbox row carries the trace context of the request. | DEC-13 |
| AC-11 | A request body containing `"currencyCode": "USD"` is accepted with the property **ignored**, and the stored payment is ZAR. | DEC-12 |
| AC-12 | The stored payment row holds the customer, stored card, sub-merchant, amount, currency, transaction ID, order number, status and timestamps. | REQ-26 |

## 9. Tests

- **Unit:** `RequestHashHelper` (stable; `["a|b","c"]` ≠ `["a","b|c"]`); `PaymentStatusView` mapping; validation rules.
- **Integration (Testcontainers + `WebApplicationFactory`):** AC-01 to AC-12. AC-04 uses `Task.WhenAll` over 10 parallel requests.

## 10. Resolved decisions

Decided by the user on 2026-12-21.

| Question | Decision |
|---|---|
| Maximum `amount` | 100,000,000 minor units (R1,000,000). |
| `AppPaymentId` uniqueness | Global. |
| Expose `OrderNumber` to the app (Q-09) | Yes, as `reference`. |

## 11. Implementation checklist

- [x] Replace the request/response shells; add `PaymentStatusView`, service interfaces, exceptions and `ProblemTypes` in Application
- [x] Migration `AddStoredCardToPayment` (after `AddStateMachineFields`)
- [x] `RequestHashHelper`, `PaymentSubmissionService`, `PaymentQueryService`, registered in `AddInfrastructure()`
- [x] `PaymentEndpoints` in `MapApi()`, OpenAPI examples for `202`, `200`, `409`, `422`
- [x] Exception → ProblemDetails mappings using `ProblemTypes`
- [x] Telemetry
- [x] Unit and integration tests, REQ-tagged
- [x] Suggested commit message in `ai/commit-notes.md`
