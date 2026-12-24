# ADR-005 — Acme rate limit enforced in a single Worker

| | |
|---|---|
| **Status** | Accepted |
| **Date** | 2026-12-21 |

## Context

Acme allows 20 requests per second **per account**, counting payment submissions and transaction queries together. A per-process limiter cannot see other processes.

## Decision

- **Only the Worker calls Acme.** The API never does (it does not even hold the API key).
- Submissions and reconciler queries share **one** limiter in one named `HttpClient` pipeline.
- **One Worker instance runs** in this assignment, with the full 20 requests per second.
- `ACME_MAX_REQUESTS_PER_SECOND` is documented as **this instance's share**. Scaling to N Workers means setting it to 20 ÷ N.
- The reconciler takes small batches (5) so queries never crowd out new payments.

## Consequences

- No distributed rate limiter or shared cache is needed.
- Throughput is capped at Acme's own limit, which is the real ceiling anyway; the outbox absorbs bursts.
- Splitting the budget statically wastes capacity when one Worker is idle. If that matters in production, a shared token bucket (for example in ElastiCache) replaces the static split without changing callers.
- The API scales independently of Acme.

## Alternatives considered

- **Distributed rate limiter from day one:** more infrastructure than one Worker needs.
- **Rely on Acme's `429` responses:** wasteful, and risks Acme throttling the account.
