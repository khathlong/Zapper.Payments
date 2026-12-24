# Decision log

## 2026-12-20: project setup

### Deviations from the setup instructions
| Item | What was done | Why |
|---|---|---|
| Stop hook | Two `dotnet test` commands instead of one | `dotnet test` accepts only one project argument. |
| Security shells | `BasicAuthVerifier` and `HmacSignatureVerifier` are implemented and tested | The fixed-time and rotation rules only mean something with real code, and the appendix gives a worked example. |
| Extra files | `.gitattributes`; `src/Zapper.Payments.Migrator/MigratorRun.cs` | Keep `demo.sh` LF on Windows; keep `Program.cs` readable. |
| Console logs | Only the trace id is attached; ASP.NET Core and EF SQL categories default to `Warning` | Readability. Override with `Logging__LogLevel__<category>`. |
| Jaeger | Pinned to `2.23.0` | Current 2.x tag at setup time. |

### Choices where the instructions were silent
- Seeded stub tokens: `tok_approve`, `tok_decline_51`, `tok_duplicate_advice`, `tok_out_of_order`.
- Acme pipeline order, outermost first: concurrency limit, retry, circuit breaker, rate limit, attempt timeout, so every
  attempt spends rate budget. The bucket holds one token to avoid bursts above the account limit.
- The stub sends no Advice for the hang scenario, so the reconciler path can be demonstrated.

### Open points for later specs
- **.NET version:** the brief says .NET 8; `net11.0` is pending confirmation.
- **Accent transliteration:** with `InvariantGlobalization`, `string.Normalize` returns the input unchanged (verified on
  SDK 11.0.101). The CardAcceptorName formatter must map accented characters itself.
- **Outbox lease:** three slow 5xx attempts can outlast the 60 s lease. The outbox spec must renew the lease or cap the
  total time.
- **Health timing:** with Postgres stopped, the API probe fails at once and the worker probe after about 30 s, but compose
  marks both unhealthy only after about 80 s (6 retries). Lower `retries` to 3 if under a minute is required.

## 2026-12-21: restructure by project responsibility

Requested by the developer. This replaces parts of the setup instructions.

| Before | After | Replaces |
|---|---|---|
| `PaymentsDbContext` and configurations in Application | In Infrastructure with the migrations; database-backed services will live there too | "Data access" decision and the Application row of the dependency table |
| App-facing models in `Api/Contracts` | In Application, by feature | Repository layout. Acme wire models stay beside the Acme client |
| Hosts registered Infrastructure's parts one by one | One entry point per project: `AddApplication`, `AddInfrastructure`, `AddApi`, `AddWorker` | Section 8 |
| Webhook verifiers and options in Infrastructure | In `Api/Security` | Repository layout |
| Background services, heartbeat and worker options in Infrastructure | In Worker | Repository layout |
| One `ContainerHealthProbe` | `ApiHealthProbe` in Api, `WorkerHeartbeat` in Worker | Section 8a |
| Api caught `DbUpdateConcurrencyException` | Infrastructure raises `ConcurrencyConflictException`; Api maps it | Section 8 |
| All options bound in `Infrastructure/Configuration` | Each project binds the variables it owns | Section 6 |

Consequences:
- Payment flow services will be implemented in Infrastructure, behind interfaces in Application that their specs define.
- `UnitTests` now also references Api, to test the verifiers.
- `AddInfrastructure(withAcmeClient: true)` is used by the Worker only, so the Api still has no Acme API key.

## 2026-12-21: naming of registration files and stub contracts

- Classes that register services are named `<Area>DependencyInjection` instead of `<Area>Extensions`.
- `GetAppPaymentId` moved to `HttpContextExtensions`, as it registers nothing.
- `Acme.Stub` contracts are one record per file, under `Contracts/Payments` and `Contracts/Webhooks`.
- One type per file applies to every project, not only the stub. Files with several records (Acme client contracts, `SubmissionOutcome` cases, the stub's `Transaction`) were split.

## 2026-12-21 — Open questions in specs 01–06 resolved

All twelve open questions were resolved as recommended. Each spec's "Resolved decisions" section holds the detail.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-01 | 01 | Maximum payment amount is R1,000,000 (`100_000_000` minor units). | Guards against obviously wrong input without restricting real use. |
| D-02 | 01 | `AppPaymentId` is unique globally, not per customer. | One ID can never refer to two payments; simpler idempotency. |
| D-03 | 02 | Acme calls retry at most twice, only on `429` and `5xx`; total timeout 60 s. | The app polls meanwhile; longer waits add no value. Timeouts are never retried (ACME-12). |
| D-04 | 02 | A `401` from Acme (bad API key) raises an immediate alert. | A bad key stops every payment. |
| D-05 | 03 | Notifications for an unknown payment are retried for 24 h, then parked. | Covers commit races and slow arrivals without retrying forever. |
| D-06 | 03 | No endpoint for parked notifications in this assignment; listed as a next step. | Out of scope; rows remain queryable in the database. |
| D-07 | 04 | Unsent payments expire after 60 s and are never sent. | A customer at a till must never be charged after walking away (DEC-04). |
| D-08 | 04 | A `404` from the transaction query is trusted only 2 minutes after the last send. | A request may still be in flight at Acme. |
| D-09 | 05 | Conflicting outcomes resolve by precedence: Payment Advice > Reconciler > Synchronous response; always flagged. | Advice is Acme's deliberate final notification. |
| D-10 | 05 | A reversal smaller than the authorised amount gives `Reversed` plus attention. | A reversal cancels the authorisation; a mismatch is an anomaly. |
| D-11 | 06 | Reversals and refunds count on their own date only. | Settlement moves money on the day the event happens. |
| D-12 | 06 | The summary keeps a `NetValue` column. | Answers "what do we owe this merchant?" directly. |

## 2026-12-21 — Corrections to specs 02 and 04

Found while checking the specs against `00-requirements.md`; approved by the user.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-13 | 02 | `NotSent` applies only when no attempt in a call could have reached Acme; otherwise the outcome is `Unknown`. The same applies to a later `401` or `400`. A failure to connect counts as not having reached Acme. | A `503` followed by a `429` or an open breaker was reported as `NotSent`, so a charged payment could expire and be marked `Failed` (REQ-24, ACME-12). |
| D-14 | 04 | `OUTBOX_LEASE_SECONDS` is 90 s. | It must exceed the 60 s total timeout of an Acme call. Closes the "Outbox lease" open point of 2026-12-20. `docker-compose.yml` and `WorkerOptions` still say 60 and change when spec 04 is implemented. |
| D-15 | 04 | Added AC-12 for the `409 E09` reused-RRN handling. | ACME-08 had no acceptance criterion for that path. |
| D-16 | 04 | A `409 E09` carrying another `TransactionID` appends `Failed` as well as the `rrn-collision` anomaly. | With only the anomaly the payment stayed `Submitted`, which the reconciler never picks up, so the app saw `Processing` for ever. |

## 2026-12-21 — Spec review findings resolved

The fresh-session review (`ai/reviews/2026-12-21-spec-review.md`) was accepted in full. The response, finding by finding, is in `ai/reviews/2026-12-21-spec-review-response.md`. Decisions taken by the user:

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-17 | 04 | Nothing is submitted to Acme after a payment's expiry. If it may already have reached Acme, it is resolved by query only; a `404` after the grace period ends as `Failed`. (Q-01) | A resend Acme never saw would be a new, late charge. |
| D-18 | 03, 05 | The Payment Advice `Amount` is the requested amount. The authorised amount comes from the synchronous response or the query; disagreement is flagged. (Q-02) | Prevents a partial authorisation being overwritten and settlement overpaying. |
| D-19 | 06 | The summary counts reversals and refunds only on payments with an approved outcome. A payment with both is counted in both columns and flagged. (Q-03) | Unapplied adjustments must not reduce what a merchant is owed. |
| D-20 | 02 | `IAcmeClient` is a public Application port taking domain entities. (Q-04) | Matches the code and AGENTS.md; mockable in unit tests. |
| D-21 | 03, 04 | Keep `BasicAuthVerifier` and `HmacSignatureVerifier` in `Api/Security`. Rename the Worker shells to `OutboxDispatchWorker`, `InboxProcessingWorker` and `ReconciliationWorker`. (Q-05) | Avoids duplicate classes and two types named `InboxProcessor`. |
| D-22 | 02, ADR-005 | One Worker runs; `ACME_MAX_REQUESTS_PER_SECOND` is a per-instance share (20 ÷ N when scaled). (Q-06) | No distributed limiter needed for the assignment. |
| D-23 | 07 | New spec 07 owns stub scenarios, seeded customers and seeded payments. (Q-07) | REQ-09 asked for seeded payments; tests need deterministic triggers. |
| D-24 | 08 | New spec 08 owns `demo.sh`. README.md and SOLUTION.md are the final documentation step. (Q-08) | Gives REQ-17 to REQ-24 a single, repeatable demonstration. |
| D-25 | 01 | `PaymentResponse` exposes `reference` (the RRN). (Q-09) | Printed on statements; support needs it; the stub's demo control uses it. |
| D-26 | ADR-001 | .NET 11 / C# 15 (Q-10) | .NET 8 is out of support; union types suit payment outcomes. |
| D-27 | 07 | Stub amount triggers use four-digit endings (`7777`, `7778`, `4290`–`4292`, `5030`). | The brief's example amount, 1999, ended in the old `999` hang trigger. |
| D-28 | 05 | `ConcurrencyRetry` runs the whole unit of work (load, changes, event append, save) in the EF execution strategy and re-runs it on an `xmin` conflict; no external calls inside it. | Caller changes and event appends commit together; nothing is silently discarded on retry. |
| D-29 | 02 | Transliteration for `CardAcceptorName` uses an explicit character map. | `string.Normalize` does nothing with `InvariantGlobalization` on. |
| D-30 | 06 | `docs/sql/` is included in the container build (`.dockerignore` exception and a `COPY` in each Dockerfile). | The embedded SQL would otherwise break every image build. |
| D-31 | 00 | Five ADRs written (001–005); specs are implemented in the order 05, 01, 07, 02, 04, 03, 06, 08. | ADRs are a source of truth in AGENTS.md; the order follows dependencies. |

## 2026-12-21 — D-13 and D-14 not carried into the revised specs

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-32 | 02, 04 | The revised specs 02 and 04 do not carry the rules of D-13 and D-14 (the earlier entries of 2026-12-21), and they are not restored. | User decision. |

## 2026-12-21 — Spec recheck findings resolved

The recheck (`ai/reviews/2026-12-21-spec-recheck.md`) was accepted in full; see `ai/reviews/2026-12-21-spec-recheck-response.md`.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-33 | 04, 05, 06 | An approved payment's authorised amount comes only from the synchronous response or the transaction query. Until confirmed it is null; the reconciler queries for it; the app sees null; the summary counts the payment as unresolved and holds its adjustments. (N-01, DEC-15) | Settlement must never pay out on an unconfirmed amount. |
| D-34 | 02, 04 | Restores D-13: a call returns "not sent" only if no attempt within it could have reached Acme; otherwise `Unknown`. (N-04, DEC-18) | An earlier attempt may have charged; only a query can tell. The previous block dropped this rule without saying so. |
| D-35 | 02 | A connection that never opens maps to `NotSent`. (N-03) | Nothing reached Acme, so expiry may still protect the customer. |
| D-36 | 02 | The client never starts an attempt after the payment's `ExpiresAt`, including retries. (N-06) | Enforces "nothing is submitted after expiry" inside the pipeline. |
| D-37 | 04 | `OUTBOX_LEASE_SECONDS` must exceed the client's total timeout by 15 s; default 90 s. Crashed attempts are therefore resolved by query, not resend. (N-14) | A lease shorter than a call would allow a concurrent resend. |
| D-38 | 07 | Historic payments are seeded through a public Application port, `IHistoricPaymentSeeder`. (N-05) | Keeps the write pattern's types internal to Infrastructure. |
| D-39 | 07 | The new seeded customers replace the setup's four. (N-10) | One set of customers, all with working tokens. |
| D-40 | 01 | An unknown `currencyCode` in a payment request is ignored, not rejected. (N-23) | Consistent with how all unknown properties are treated. |

## 2026-12-21 — Spec 05 implemented

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-41 | 05 | `payment_events` gains a nullable `AcmeTransactionAt` column; §5 and §8 amended. Approved by the user. | §6.3 takes the payment's `AcmeTransactionAt` from its events, but no column held it. |
| D-42 | 05 | `AcmeClient` only compiles against the new port; it had no results to map yet. | The mapping arrives with spec 02. |
| D-43 | 05 | `PaymentProjectionUpdater` also derives from events added earlier in the same unit and not yet saved. | A second call in one unit would otherwise ignore them. |
| D-44 | 05 | An `Anomaly` event with no reason is reported as `unspecified`. | It must still raise `RequiresAttention`. |

## 2026-12-21 — Spec 01 implemented

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-45 | 01 | `RequestHashCalculator` and `PaymentResponseMapper` are public static classes in `Infrastructure/Payments`. | §9 asks for unit tests of both; `UnitTests` cannot see Infrastructure internals. |
| D-46 | 01 | The service does not set `Payment.Status`; the updater derives `Pending` from the `Created` event. | Same result as §5.1, without a direct status write (AGENTS.md §4). |
| D-47 | 01 | The idempotency-conflict `Warning` is the one `GlobalExceptionHandler` writes; the service logs no second one. | Each failure is logged once. |
| D-48 | 01 | Validation errors keep the framework's field keys (`AppPaymentId`, not `appPaymentId`), and timestamps end `+00:00`, not `Z` as in the §4 example. | Framework defaults; neither is a stated rule. |

## 2026-12-21 — Spec 07 implemented

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-49 | 07 | A `7777` payment is recorded as approved whatever its token. | §4 says "record the payment as approved". |
| D-50 | 07 | `outcome` in `/_stub/transactions/{id}` is the response code, such as `00`. | §5 names the field without a format. |
| D-51 | 07 | After its hang, `7778` answers `504 E50`. A resend during a `7777` hang answers `Processing`, as the query does. | §4 does not say; the client has given up by then. |
| D-52 | 07 | A known `transactionUuid` resends the stored event; the other body fields are ignored. | The redelivered body must be identical (AC-05). |
| D-53 | 07 | The order-number query moved from `PaymentSubmissionService` to `PaymentsDbContextExtensions`. | The historic seeder needs the same sequence. |
| D-54 | 07 | The new cards have new IDs. A database seeded before this keeps the four old customers beside them. | Seeding only inserts; `docker compose down -v` gives the clean set. |
| D-55 | 07 | `IntegrationTests` also references `Migrator`, and hosts the stub on Kestrel. | The seed test runs the Migrator itself; the in-memory server held client timeouts until the hang ended. |

## 2026-12-21 — Spec 02 implemented

The user approved spec 02 in chat.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-56 | 02 | The connect timeout is 5 s. | §7 maps a connect timeout to `NotSent` but names no value; it must be well inside the 35 s attempt timeout. |
| D-57 | 02, 04 | The client logs `Error` on `Misconfigured`; the `acme.misconfigured` counter is left to spec 04's outcome handling. | Spec 04 §4 increments it; counting in both places would double it. |
| D-58 | 02 | Connection failures are never retried inside the pipeline. | §8 and AGENTS.md allow retries on `429` and `5xx` only. |
| D-59 | 02 | The request builder, response mapper, `SastClock`, redactor, transliterator and transport classifier are public. | `UnitTests` cannot see Infrastructure internals (as D-45). |
| D-60 | 02 | A card token of four characters or fewer is stored as `****`. | "`****` + last 4" would show the whole token. |
| D-61 | 02 | `FACILITATOR_NAME` must also be plain ASCII without an asterisk. | Anything else moves or duplicates the positional asterisk. |
| D-62 | 02 | Pipeline tests are in `IntegrationTests`. | Every call writes an audit row, so they use a real database. |

## 2026-12-21 — Spec 04 implemented

The user approved spec 04 in chat.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-63 | 04 | A `404` from the query never fails a payment already approved by a Payment Advice; it is queried again. Decided by the user. | §5.3 did not cover this case, and the Advice proves Acme received it. |
| D-64 | 04 | A payment counts as resolved only once it has an outcome and, if approved, a confirmed amount. The `unresolved-24h` anomaly also covers unconfirmed amounts. | Otherwise a query that settles nothing is counted as progress. |
| D-65 | 04 | The release backoff is chosen by `ClaimCount`. Batch sizes and the 500 ms dispatch interval are constants, not settings. | `ClaimCount` also counts failures before sending; the spec names no variables. |
| D-66 | 04 | The "expiry under 23 h" start-up rule needs no new code. | `PAYMENT_SUBMISSION_EXPIRY_SECONDS` is already limited to 1–3600. A test covers it. |
| D-67 | 04 | Hosted services stop concurrently, and calls in flight are abandoned 5 s before the 45 s shutdown timeout. | Stopped one after another, one loop would keep claiming while another drained. |
| D-68 | 04 | The dispatcher and reconciler decision tables are tested in `IntegrationTests`, with Moq on `IAcmeClient`; only the pure rules are unit tests. | Both write to the database, which is never mocked. |
| D-69 | 04 | AC-12 and AC-15 write the Advice event directly. | The inbox processor arrives with spec 03. |

## 2026-12-21 — Spec 03 implemented

The user approved spec 03 in chat.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-70 | 03 | A stored body whose fields have the wrong type (such as a fractional amount) is parked as `unparseable` by the processor. | §4.1 only reads the key on receipt, and retrying cannot make such a body readable. |
| D-71 | 03 | A dedupe key containing a NUL character is hashed, like one over 150 characters. | JSON can escape a NUL, which Postgres cannot store; Acme would get `503` for ever. |
| D-72 | 03 | Any failure to store a notification answers `503`, raised as `WebhookInboxUnavailableException`. | Acme resends on anything but `200`, and the Api does not reference the database driver. |
| D-73 | 03 | Mapping anomalies keep the `advice:` or `status:` event key. | §5.2 gives one key per source for every row of its tables. |
| D-74 | 03 | `IInboxProcessor` is registered with the Acme client, so only the Worker has it. | It needs `ACME_MERCHANT_ID`, which `AcmeClientOptions` already binds there. |
| D-75 | 03 | A declined Advice also carries Acme's transaction time. | Spec 05 §6.3 takes `AcmeTransactionAt` from any event of the outcome. |
| D-76 | 03 | The key reader, mapper and retry schedule are public. | `UnitTests` cannot see Infrastructure internals (as D-45). |

## 2026-12-21 — Spec 06 implemented

The user approved spec 06 in chat.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-77 | 06 | The end of the window is `date + 22 hours` read as UTC, not the start plus `interval '1 day'`. The bounds are the same. | Adding a day to a `timestamptz` follows the session's daylight-saving rules, so `psql` could differ from the API. |
| D-78 | 06 | The named CTEs return one row per contribution; `totals` and `attention` group their union. | Counts each flagged payment once without a five-way outer join. |
| D-79 | 06 | The endpoint takes `date` as text and parses `yyyy-MM-dd` itself. | A missing or malformed date must give `ValidationProblemDetails` naming the field. |
| D-80 | 06 | `DailySummaryService` is public. | `UnitTests` cannot see Infrastructure internals (as D-45). |

## 2026-12-21 — Spec 08 implemented

The user approved spec 08 in chat.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-81 | 08 | Scenario 5 runs (a) and (b) and prints one line. | §3 lists one scenario 5, and the sample summary counts 11. |
| D-82 | 08 | `demo.sh` strips carriage returns from `jq` output. | `jq` on Windows writes CRLF, which breaks string comparisons in Git Bash. |
| D-83 | 08 | No NUnit tests were added. The script is the test; its runs are recorded in `ai/reviews/`. | The spec's only artefact is a shell script. |

## 2026-12-22 — Application folder layout

The user asked for this and chose the layout in chat.

| # | Spec | Decision | Rationale |
|---|---|---|---|
| D-84 | 01–07 | Each `Application` feature folder is split by kind (`Interfaces`, `Models`, `Enums`, `Exceptions`, `Constants`), with namespaces to match. A sub-folder exists only where that kind does. The feature folders named in the specs stay the parents; spec 01 §3 lists the new paths. | Interfaces, records, enums and classes were mixed in one folder. |
| D-85 | 01 | `IdempotencyConflictException` is renamed to `DuplicatePaymentConflictException`, and spec 01 follows. The `ProblemTypes.IdempotencyConflict` URI is unchanged, so the API contract is the same. | The user asked for it: the old name can be misread as having an interface `I` prefix. |
| D-86 | 02–06 | `Infrastructure` follows the D-84 layout: interfaces, records and exceptions move to `Interfaces`, `Models` and `Exceptions` under their feature. Classes stay at the feature root. `Acme/Contracts` holds wire records only, so `AcmeJson` moves up to `Acme` (spec 02 §3 updated). | The user asked for the `Application` rules to apply here too. |
| D-87 | 01–08 | Every project is laid out kind first, then feature; injected classes end in `Service` and have interfaces; static support classes end in `Helper`; public constants, retry limits and delays live in `Constants`. Rules are in `AGENTS.md` Â§5, which supersedes the folder columns in the specs, D-84 and D-86. Class names in the specs and skills were updated. | The user set these rules and chose the options in chat. |
| D-88 | — | Compose containers are named `payments.<role>`; the connection string uses the host `payments.database`; the local database password is `postgres`. Compose service names are unchanged, so `docker compose` commands and `demo.sh` work as before. | The user asked for it. |
| D-89 | — | Passwords, keys, secrets and the Advice username have no default in `docker-compose.yml`; compose requires them from `.env`. `.env.example` keeps local test values. `demo.sh` and CI copy it when `.env` is missing. | The user asked for no secrets in the compose file. |
| D-90 | — | The compose database is published on host port 5433; inside the compose network it stays 5432. | A local PostgreSQL service holds 5432, so clients on the host reached it instead of the container. |
| D-91 | — | For debugging, all applications run on the host beside the containers: API on 5180, stub on 5190, own database `payments_debug`. Settings are in git-ignored `launchSettings.json` files. | The user wants to debug every application without affecting the containers. |
| D-92 | 02 | The session in which the Acme client was built is exported to `ai/sessions/` as readable Markdown. Names, email addresses, the user folder, keys and passwords are placeholders; system prompts, injected context and private reasoning are left out; long tool output is cut. | REQ-38 asks for personal information to be removed. |
