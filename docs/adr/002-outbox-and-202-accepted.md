# ADR-002 — Transactional outbox and `202 Accepted`

| | |
|---|---|
| **Status** | Accepted |
| **Date** | 2026-12-21 |

## Context

Acme can take up to 30 seconds to answer, is limited to 20 requests per second across the account, and may not answer at all. If the API called Acme while the app waited, slow issuers would tie up request threads, a crash mid-call would leave no record that a payment may have been sent, and the rate limit would have to be enforced across every API instance.

## Decision

`POST /payments` stores the payment, its first event and an **outbox row in one database transaction**, and returns `202 Accepted` with a `Location` and `Retry-After`. A Worker claims outbox rows (`FOR UPDATE SKIP LOCKED` with a lease) and sends them to Acme. The app polls `GET /payments/{id}`.

Delivery is **at least once**. A resend always reuses the payment's original `TransactionID`, so Acme replays the stored outcome instead of charging again. Nothing is submitted after the payment's 60-second expiry: a payment never sent is failed, and one that may have reached Acme is resolved by the transaction query only.

## Consequences

- The API stays fast and never depends on Acme's latency or availability.
- No accepted payment can be lost: if it is in the database, it will be sent or resolved.
- All Acme traffic leaves from one place, so the rate limit, graceful shutdown and scaling are handled in the Worker (ADR-005).
- The app sees `Processing` briefly and must poll. Typical approval latency rises by the polling interval (about 1 s).
- The design never claims "exactly once". Correctness comes from idempotency: the app's payment ID, the reused `TransactionID`, and unique event keys.

## Alternatives considered

- **Call Acme synchronously in the API:** simpler, but a 30-second issuer blocks the request, and a crash mid-call loses the knowledge that money may have moved.
- **Save first, then call inline, with a reconciler as the safety net:** close to this design, but the rate limit and shutdown handling would be spread across API instances.
- **A message broker (SQS, RabbitMQ):** adds infrastructure without removing the need to write the payment and the message atomically; the outbox is still needed.
