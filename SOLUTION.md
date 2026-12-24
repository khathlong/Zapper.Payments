# Solution

How the service works, why it is built this way, what it assumes and where it falls short. Run instructions are in
[README.md](README.md). The requirement IDs (`REQ-xx`) are defined in
[ai/specs/00-requirements.md](ai/specs/00-requirements.md).

## Design and trade-offs

```
app ──POST /payments──▶ API ──▶ PostgreSQL ◀── Worker ──▶ Acme (stub)
app ──GET  /payments──▶ API        ▲  payments, events,        │
                                   │  outbox, inbox            │
Acme ──webhooks──▶ API ──inbox─────┘◀──────────────────────────┘
```

The API stores things and answers; only the Worker calls Acme.

| Decision | What we gain | What it costs | Record |
|---|---|---|---|
| `202 Accepted` with a transactional outbox | The API does not depend on Acme's latency; an accepted payment cannot be lost | The app has to poll | [ADR-002](docs/adr/002-outbox-and-202-accepted.md) |
| Status derived from an append-only event log | Duplicates and arrival order cannot change the result | Each write re-reads the payment's events; a rule change needs a re-projection for old payments | [ADR-003](docs/adr/003-event-log-derived-state.md) |
| Notifications stored in an inbox, then answered `200` | Acknowledgement is fast and nothing is processed before it is saved | State lags the notification by about a second | [spec 03](ai/specs/03-webhooks-inbox.md) |
| Never charge late: nothing is submitted after 60 s | A customer who has walked away is not charged | A payment that waited too long ends as `Failed` | [spec 04](ai/specs/04-outbox-dispatch-reconciler.md) |
| One Worker owns Acme's rate limit | No distributed limiter | Throughput and availability of sending depend on one instance | [ADR-005](docs/adr/005-rate-limit-single-worker.md) |
| Summary counts each event on the SAST day it happened | A settled day is not restated by a later refund | A payment's story can span several days | [ADR-004](docs/adr/004-summary-day-and-event-date.md) |
| .NET 11 and C# 15 instead of .NET 8 (confirmed by Zapper) | A supported runtime and exhaustive union types for outcomes | A two-year support window | [ADR-001](docs/adr/001-dotnet-11-and-csharp-15.md) |

### How the hard cases are handled

| Case | Handling |
|---|---|
| The app sends the same payment twice | `appPaymentId` is unique. The same request returns the existing payment (`200`); a different one gets `409`. |
| Acme does not answer in time | The payment stays `Processing`. The reconciler asks the transaction query; it is never resubmitted blindly. |
| A send has to be repeated | It reuses the `TransactionID` and `OrderNumber` stored before the first call, and only before expiry. |
| The query says "not found" | Believed only 2 minutes after the last send, then the payment is `Failed`. Never for one already approved. |
| Duplicate notification | Dropped by a unique dedupe key in the inbox, and again by a unique event key on the payment. |
| Refund or reversal before the approval | Kept as an event and applied once the approval and its authorised amount are known. |
| Partial authorisation | The requested and authorised amounts are stored separately. Only the synchronous response or the query sets the authorised one. |
| Contradictory data (over-refund, conflicting outcomes) | The payment is flagged (`requires_attention`) and logged; nothing throws. |
| Two writers on one payment | `xmin` optimistic concurrency; the whole unit of work is re-run, at most 3 times. |

Calls to Acme go through one pipeline: 60 s in total, at most two retries (on `429` and `5xx` only), a circuit
breaker, one rate limiter shared by submissions and queries, a limit on concurrent calls and 35 s per attempt.

The design is at-least-once, not exactly-once. Correctness comes from idempotency at each step.

## Data model

PostgreSQL, mapped with EF Core. Money is `bigint` in minor units, times are `timestamptz` in UTC, internal IDs are
version 7 UUIDs.

| Table | Holds | Key constraints |
|---|---|---|
| `sub_merchants` | Zapper identifier, trading name, city, region, country, MCC | Primary key is the Zapper identifier |
| `stored_cards` | Acme token, owning customer, e-mail | One active card per customer (partial unique index) |
| `payments` | The request, the references sent to Acme and the current projection | Unique `app_payment_id`, `transaction_id`, `order_number` |
| `payment_events` | Every change in a payment's life, append-only | Unique (`payment_id`, `source_event_key`) |
| `outbox_messages` | Payments waiting to be sent, with lease, attempts and expiry | Partial index on unprocessed rows |
| `inbox_messages` | Every authenticated notification, raw, with its processing state | Unique (`source`, `dedupe_key`) |
| `acme_interactions` | One row per call to Acme: redacted request, response, status, duration | Index on (`payment_id`, `occurred_at`) |

A sequence, `order_number_seq`, supplies the digits of `OrderNumber`.

### Choices

- **Events are the history, `payments` is a cache of their meaning.** Reads and reconciliation use the row; the event
  log answers "how did it get here?" and feeds reversals and refunds into the summary.
- **Work queues live in the same database.** A payment and its outbox row commit together, so no broker is needed.
  Workers claim rows with `FOR UPDATE SKIP LOCKED` and a lease. The cost is polling and queue churn in the main
  database.
- **Raw notification bodies are kept.** A mapping bug can be diagnosed from what Acme actually sent.
- **Audit is written in its own transaction**, so it survives a failed business transaction. A failure to write it
  never changes a payment's outcome; it is counted in `acme.audit_failures`.
- **Card tokens and e-mail addresses are masked** in the audit table. `stored_cards` holds them in clear.
- **The daily summary is one SQL file**, [docs/sql/daily-summary.sql](docs/sql/daily-summary.sql), embedded by the API
  and runnable in `psql`, so the two cannot drift.

### Expected evolution

| When | Change |
|---|---|
| Customers hold several cards | The app sends a card ID; drop the one-active-card index |
| More currencies or acquirers | Accept a currency on the request; add a `CardAcceptorName` format per acquirer |
| Volume grows | Partition `payment_events`, `inbox_messages` and `acme_interactions` by month; delete or archive processed outbox and inbox rows |
| Reports slow down payments | Index `payments.outcome_at`, then move reporting to a read replica or a daily summary table |
| Settlement is reconciled against Acme | Index `recon_id` and add a table for imported settlement lines |
| Real card data | Encrypt `stored_cards.token` and `email`; set retention periods for bodies and e-mail addresses |
| Schema changes with no downtime | Expand, migrate, contract: the old version must run against the new schema |

## Assumptions

**The app and our data**

- The app request names a customer, not a card, so each customer has exactly one active card.
- Every payment is in ZAR, sent explicitly. The amount is between 1 cent and R1,000,000.
- `appPaymentId` is unique across all customers. Unknown properties in a request are ignored.
- Authentication of our API's callers is out of scope, as the brief says.
- A decline is worth retrying (as a new payment) only for response code `91`.
- A summary day is the SAST calendar day.

**Acme**

- A payment is approved only when the response code is `00`.
- A repeated `TransactionID` within 24 hours replays the stored outcome without a second charge.
- The Retrieval Reference Number is the first 12 characters of `OrderNumber`; reversal and refund notifications
  identify the payment by it.
- The `Amount` in a Payment Advice is the requested amount, not the authorised one.
- A reversal cancels the whole authorisation; a smaller one is applied and flagged.
- Times are SAST without an offset, converted with a fixed +02:00.
- A request that never opened a connection did not reach Acme.

### Simulated Acme behaviour

`src/Acme.Stub` stands in for Acme. It shares no code with the service. The card token chooses the outcome (approved,
declined with `51`, `05` or `91`, duplicate Advice, partial authorisation, Advice before the response) and the last
four digits of the amount choose the transport behaviour (hang, `429`, `503`). It also replays a repeated
`TransactionID`, rejects a reused reference with `409 E09`, enforces 20 requests a second, resends unacknowledged
webhooks three times and adds an unknown field to everything it sends. Reversals and refunds are triggered through a
demo endpoint.

The full catalogue is in [src/Acme.Stub/README.md](src/Acme.Stub/README.md). The stub follows our reading of the
brief's appendix; nothing has been tested against a real Acme.

## Known limitations

**Correctness and recovery**

- Acme resends a notification only three times. If our database is down for that whole window, a refund or reversal
  is lost, and the reconciler cannot recover it because it only queries unresolved payments. Recovery is to compare
  against Acme's settlement file by `ReconID`; in production, ask Acme for a longer resend policy or a replay
  endpoint.
- An approval whose authorised amount the query never confirms stays unconfirmed and has to be settled by hand. After
  24 hours it is flagged and queried hourly.
- Flagged payments and parked notifications are kept in the database but have no endpoint or screen to view or
  resolve them.
- The attempt cap on an outbox row is checked after the row and its payment are loaded, so a row that fails while
  loading is retried without limit.
- The daily summary is a point-in-time view: a late notification can change a past day's figures. Settle a day only
  after a buffer, and check `unresolvedCount` and `attentionCount` first.

**Throughput**

- The dispatcher claims up to 10 payments and waits for all of them before claiming more. One call that hangs holds
  the next batch for up to 35 s (longer with retries), and payments that wait past 60 s are failed unsent. Claiming
  continuously, up to a limit of calls in flight, would remove this.
- One Worker runs. While it is down nothing is sent, and payments older than 60 s are failed, never charged late.

**Before production**

- The Migrator always inserts the demo sub-merchants, cards and payments. Seeding needs a switch.
- The API has no caller authentication, and serves `/scalar` and the OpenAPI document to anyone who can reach it.
- Only the FNB `CardAcceptorName` format is implemented.

## Configuration

Settings come from environment variables only. Required values are validated at start-up; a missing one stops the
service. Secrets have no default in `docker-compose.yml`: compose reads them from `.env` (copied from
`.env.example`). `.env` also overrides the other values marked "`.env`"; the rest are fixed in `docker-compose.yml`.

| Variable | Compose default | Used by | `.env` | Purpose |
|---|---|---|---|---|
| `POSTGRES_PASSWORD` | none, required | PostgreSQL | yes | Database password; compose builds the connection string from it |
| `PAYMENTS_DB_CONNECTION` | built by compose | API, Worker, Migrator | no | PostgreSQL connection string (secret) |
| `ACME_BASE_URL` | `http://acme-stub:8080` | Worker | no | Where Acme is |
| `ACME_API_KEY` | none, required | Worker, stub | yes | Bearer token for Acme (secret) |
| `ACME_MERCHANT_ID` | a test GUID | API, Worker, stub | yes | Our merchant account |
| `ACME_ADVICE_USERNAME` | none, required | API, stub | yes | Basic auth user for Payment Advice |
| `ACME_ADVICE_PASSWORD` | none, required | API, stub | yes | Basic auth password (secret) |
| `ACME_ADVICE_PASSWORD_PREVIOUS` | empty | API | yes | Old password, still accepted while rotating |
| `ACME_WEBHOOK_SECRET` | none, required | API, stub | yes | HMAC key for Transaction Status (secret) |
| `ACME_WEBHOOK_SECRET_PREVIOUS` | empty | API | yes | Old secret, still accepted while rotating |
| `ACME_REQUEST_TIMEOUT_SECONDS` | `35` | Worker | no | Timeout of one attempt |
| `ACME_MAX_REQUESTS_PER_SECOND` | `20` | Worker | no | This instance's share of Acme's limit |
| `FACILITATOR_NAME` | `ZAP` | Worker | no | Start of `CardAcceptorName`: 3, 7 or 12 ASCII characters |
| `ACQUIRER` | `FNB` | Worker | no | `CardAcceptorName` format; only `FNB` |
| `PAYMENT_SUBMISSION_EXPIRY_SECONDS` | `60` | API, Worker | no | Nothing is submitted after this |
| `OUTBOX_LEASE_SECONDS` | `90` | Worker | yes | How long a claimed outbox row stays locked; at least 75 |
| `RECONCILER_INTERVAL_SECONDS` | `10` | Worker | yes | How often unsettled payments are queried |
| `ACME_STUB_HANG_SECONDS` | `45` | Acme stub | yes | How long hang triggers hold a response; above 35 |
| `ACME_STUB_ADVICE_DELAY_MS` | `200` | Acme stub | yes | Delay before a Payment Advice is sent |
| `ACME_STUB_ADVICE_URL`, `ACME_STUB_STATUS_URL` | the API's webhooks | Acme stub | no | Webhook targets |
| `LOG_LEVEL` | `Information` | all | yes | Default log level |
| `LOG_FORMAT` | `text` | API, Worker, Migrator | yes | `text` or `json` |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | empty | API, Worker, Migrator | yes | Where to export telemetry; empty exports nothing |
| `OTEL_SERVICE_NAME` | per service | API, Worker, Migrator | no | Name in telemetry |

## AWS deployment

Nothing has been deployed and there is no infrastructure as code (out of scope). This is how the containers are meant
to run.

| Piece | AWS |
|---|---|
| Images | ECR, built by CI from the three service Dockerfiles; they run as a non-root user. The stub is not deployed |
| API | ECS Fargate service, two or more tasks behind an Application Load Balancer |
| Worker | ECS Fargate service, one task, no inbound traffic |
| Migrator | One-off ECS task, run to completion before the services are updated (once seeding can be switched off) |
| Database | RDS for PostgreSQL, Multi-AZ, automated backups, TLS in the connection string |
| Network | Private subnets for tasks and database. Only `/webhooks/*` is public, over HTTPS; `/payments` and `/reports` stay internal until callers are authenticated. A NAT gateway gives the Worker a fixed address for Acme |

### Configuration and secrets

- The connection string, API key, Advice password and webhook secret live in Secrets Manager and reach tasks as
  environment variables through the task definition. Everything else is plain task configuration or Parameter Store.
- Only the Worker's task gets the Acme API key, and only the API's task gets the webhook credentials.
- To rotate a webhook credential: put the old value in `*_PREVIOUS` and the new one in the main variable, redeploy the
  API, change it at Acme, then clear `*_PREVIOUS`.

### Scaling

- **API:** stateless; scale on CPU or request count. It does not call Acme, so it scales without affecting the rate
  limit. Watch the number of database connections.
- **Worker:** one task. Claiming is safe with several (`SKIP LOCKED` and leases), but the rate limit is per process,
  so N tasks need `ACME_MAX_REQUESTS_PER_SECOND` set to 20 ÷ N. Deploy with `minimumHealthyPercent` 0 and
  `maximumPercent` 100 so that two never run at once during a release.
- **Ceiling:** Acme's 20 requests a second, shared by submissions and queries. Scaling our side does not raise it.

### Graceful shutdown with work in flight

- The **API** finishes requests in progress (the default 30 s). A request that commits has its outbox row; one that
  does not is repeated by the app with the same `appPaymentId`.
- The **Worker** stops claiming at once. Acme calls in flight may finish: its shutdown timeout is 45 s and calls are
  abandoned at 40 s. Set the ECS `stopTimeout` to 60 s, as compose does.
- A call that is cut off leaves its row leased and unprocessed. When the lease ends it is resent with the same
  `TransactionID` if still inside the expiry, and otherwise settled by query. Inbox rows are processed again. Nothing
  is lost and nothing is charged twice.

### Logs, metrics and diagnostics

- **Logs:** set `LOG_FORMAT=json` and ship to CloudWatch. Lines written while a payment is handled carry
  `AppPaymentId`, `TransactionId` and `OrderNumber`, plus the trace ID. Card tokens, e-mail addresses and secrets are
  not logged.
- **Traces and metrics:** OpenTelemetry over OTLP to a collector (ADOT) sidecar, then X-Ray and CloudWatch. The trace
  context is stored on outbox and inbox rows, so one trace follows a payment across processes.
- **Health:** the load balancer uses `/health/ready` (database only; never Acme, so an Acme outage does not restart
  our tasks). `/health/live` checks only the process. The Worker has no HTTP server; its container health check is
  `dotnet Zapper.Payments.Worker.dll --health-check`, which reads a heartbeat file.
- **Investigating a payment:** `payments` for its state, `payment_events` for its history, `acme_interactions` for
  what was sent and received, `inbox_messages` for notifications.

Alarms to create (names are the meters in `Zapper.Payments`; thresholds are starting points):

| Signal | Alarm when | Likely meaning |
|---|---|---|
| `acme.misconfigured` | above 0 | Acme refuses our API key: every payment is failing |
| `reconciler.not_received` | a burst | Wrong query URL or merchant ID, rather than lost payments |
| `acme.circuit.state` | open (2) for over a minute | Acme is down |
| `outbox.backlog.age` | above 30 s | The Worker is down or too slow; payments will expire |
| `payments.expired` | rising | As above |
| `inbox.backlog.age` | above 5 minutes | Notifications are not being applied |
| `inbox.parked` | rising | Notifications that need a person |
| `payments.unknown.oldest_age`, `payments.submitted.oldest_age` | above 1 hour | Outcomes are not being resolved |
| `webhooks.auth_failures` | rising | Rotation mistake or probing |
| `acme.rate_limited` | sustained | The rate share is wrong, or another client uses the account |

## AI workflow and tools

### Tools

| Tool | Used for |
|---|---|
| Claude Code (commits are co-authored by Claude Sonnet 5.5) | Project setup, writing specs and ADRs, reviewing them (including a fresh-session review), implementing each spec with its tests, running the demo, writing this documentation |

No other AI tool was used.

### Context given

- [AGENTS.md](AGENTS.md), loaded by [CLAUDE.md](CLAUDE.md): invariants (money, idempotency, state, webhooks),
  project ownership, patterns used and banned, and the rule to stop and ask.
- The brief, extracted into [requirements with IDs](ai/specs/00-requirements.md), then one spec per feature with
  acceptance criteria, and [ADRs](docs/adr/) for the main decisions.
- Three project skills in `.claude/skills/`, each with its reason in the [skill log](ai/skill-log.md).
- A Stop hook in `.claude/settings.json` that builds and runs the unit and architecture tests after each turn.

### Task breakdown and delegation

1. Scaffold the solution, hosts, persistence, containers, tests and guard rails.
2. Write specs 00 to 08, review them, and fix the findings before any feature code.
3. Implement one approved spec at a time in dependency order (05, 01, 07, 02, 04, 03, 06, 08), tests first, tagged
   with requirement IDs. Claude never commits.
4. Demonstrate with `demo.sh`, then write the documentation.

Claude drafted and implemented. The decisions recorded as the author's: approving each spec, the open questions on
behaviour and money (for example never charging late, and never settling on the Advice amount), the restructure by
project responsibility and the naming rules. They are in the [decision log](ai/decision-log.md).

The author also wrote and edited code by hand, reviewed the changes before approving each spec, and ran and checked the demo personally.

### Review and iteration

Specs went through three rounds in [ai/reviews](ai/reviews/): a review, a recheck of its fixes and a final check.
Each finding was answered and the decisions logged. Deviations found while implementing were recorded in the decision
log (D-41 onwards), not absorbed silently.


## How AI-generated work was validated

### What was checked

| Check | How |
|---|---|
| Behaviour | Unit tests, FsCheck property tests (any order or repetition of events gives the same state) and integration tests on a real PostgreSQL. On 2026-12-21: 203 unit, 9 architecture and 163 integration tests passed |
| Structure | Architecture tests for project references and database access; warnings are errors |
| Known values | The HMAC worked example from the brief; `CardAcceptorName` golden strings |
| The whole system | `./demo.sh`, 11 scenarios, passing on two consecutive runs, plus a forced failure to prove it can fail ([evidence](ai/reviews/2026-12-21-spec-08-demo-run.md)) |
| Specs | The three review rounds above |

CI ([.github/workflows/ci.yml](.github/workflows/ci.yml)) builds, tests and builds the images.

### What was rejected or rewritten

Found by AI review of AI-written specs, decided by the author where it affected behaviour, and fixed before or during
implementation:

| Problem in the AI's work | Change |
|---|---|
| A Payment Advice would overwrite a partial authorisation with the requested amount, overpaying settlement | The authorised amount comes only from the response or the query (D-18, D-33) |
| A payment could be charged long after it had expired | Nothing is submitted after expiry; query only (D-17) |
| A `503` followed by a `429` could be reported as "not sent", so a charged payment could be marked `Failed` | "Not sent" only if no attempt could have reached Acme (D-13, D-34) |
| The accent transliteration did nothing with this build's globalisation settings | Explicit character map (D-29) |
| The stub's hang trigger matched the brief's example amount, 1999 | Four-digit amount endings (D-27) |
| A query `404` could mark an Advice-approved payment as failed | An approved payment is only queried again (D-63) |
| The setup put the database context in Application and wired Infrastructure from the hosts | Restructured by project responsibility |

