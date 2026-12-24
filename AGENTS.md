# AGENTS.md

Standing instructions for any AI coding agent working in this repository. Read this file in full before every task. Use British English in prose, comments, commit messages and docs.

---

## 1. What this service is

Zapper is a payment facilitator. The Zapper app submits a payment for a **customer** and a **sub-merchant**. This service looks up the customer's stored card token and the sub-merchant's details, submits the payment to **Acme Pay** (a fictional gateway, simulated by `src/Acme.Stub`), keeps a local record, and keeps that record correct as Acme sends notifications: approvals, declines, reversals and refunds. It also produces a daily settlement summary per sub-merchant and currency.

Acme is slow (up to 30 s), rate-limited (20 requests per second per account), sends duplicate and out-of-order notifications, and reports gateway status separately from the bank's decision. Most of the work in this repository is about being correct despite that.

## 2. Sources of truth, in order

1. **The assessment brief**, extracted into `ai/specs/00-requirements.md` with requirement IDs (`REQ-xx`).
2. **This file** (invariants and architecture rules).
3. **Feature specs** in `ai/specs/01-…` onwards.
4. **ADRs** in `docs/adr/`.

If two of these conflict, or a spec is ambiguous, **stop and ask**. Do not resolve it silently in code.

## 3. Workflow (spec-driven)

1. Read the spec for the task in `ai/specs/` and the requirement IDs it covers.
2. Write failing tests from the acceptance criteria first. Tag each test with its requirement: `[Property("Req", "REQ-07")]`.
3. Implement the smallest change that makes them pass.
4. Run `dotnet build` (zero warnings) and the relevant tests.
5. Tick the item in the spec and note any decision in `ai/decision-log.md`.

Spec status:
- **Only implement specs whose status is `Approved`.** Every spec starts with a status line: `Draft` → `Approved` → `In progress` → `Done`. Never code against a `Draft` spec. When you start an `Approved` spec, set it to `In progress`; when its definition of done is met, set it to `Done`. Only the user moves a spec from `Draft` to `Approved`.
- The status line sits in the table at the top of the spec:

  ```markdown
  # 01 — Payment submission

  | | |
  |---|---|
  | **Status** | Draft |
  | **Covers** | REQ-01, REQ-03, … |
  | **Depends on** | 00-requirements |
  | **Last updated** | 2026-12-21 |
  ```

Rules:
- **Never change a spec silently.** Propose the change, wait for approval, then record it in `ai/decision-log.md`.
- **Work on one spec item at a time.** No unrequested features, refactors or "while I'm here" changes.
- Use the skills in `.claude/skills/` when the task touches their area (`implement-spec-item`, `acme-integration`, `persistence-conventions`).
- **Do not run `git commit`, `git push` or any history-changing git command.** The user commits once all changes are implemented. You may stage files (`git add`) when asked. At the end of each task, give a one-line suggested commit message (e.g. `feat(payments): reject reused AppPaymentId with different body (REQ-03)`) and add it to `ai/commit-notes.md`, so the user can commit in logical steps later.

## 4. Domain invariants (hard rules)

Breaking any of these is a defect, even if the tests pass.

**Outcomes**
- A payment is **approved only when the response code is `"00"`** (`ResponseDetail.Code` on the API, `ResponseCode` on Advice). `TransactionStatus: Success` only means the gateway processed the message.
- Status-like fields from Acme (`TransactionStatus`, `RequestType`, `transactionType`) are **strings**, never enums: Acme adds values (`Processing`, `Other`) without notice. Unknown JSON fields are ignored.
- `AuthAmount` may be less than `Amount` (partial authorisation). Store both; never assume they are equal.
- The Payment Advice `Amount` is the **requested** amount. The authorised amount comes only from the synchronous response or the transaction query.

**Idempotency and retries**
- `AppPaymentId` is unique. Same ID and same request → return the existing payment. Same ID and a different request (by `RequestHash`) → `409` ProblemDetails.
- A payment's `TransactionId` and `OrderNumber` are generated **once**, stored **before** the first call to Acme, and **reused on every resend**. Never generate a new `TransactionId` for a retry.
- **Nothing is submitted to Acme after a payment's `ExpiresAt`.** If an earlier attempt may have reached Acme, resolve it by the transaction query only; never resubmit. (Acme replays outcomes for 24 hours; the 60 s expiry keeps every resend well inside that window.)
- On a timeout, mark the payment `Unknown` and resolve it through the transaction query endpoint. **Never resubmit blindly.**
- **Never charge late:** an outbox row not yet sent and past `ExpiresAt` becomes `Failed` and is never sent.
- A `409 E09` from Acme means the RRN is already used; it carries the original `TransactionID`. Treat it as a reconciliation signal, not a plain error.

**State**
- Payment status is **derived from `payment_events`** through `PaymentStateMachine`. Never set `Payment.Status` directly from a single message.
- `payment_events` is append-only. Never update or delete a row.
- Out-of-order events (e.g. a refund before its approval) are kept and applied when they make sense, never dropped.
- Anomalies (refund larger than the authorised amount, refund or reversal on a declined payment, synchronous response disagreeing with Advice) set `RequiresAttention` and are logged. **Never throw on bad upstream data.**

**Webhooks**
- Payment Advice: HTTP Basic auth. Transaction Status: HMAC-SHA256 over the **exact raw request bytes**, Base64, in `x-signature`. Read the raw body **before** deserialising.
- Compare credentials and signatures with `CryptographicOperations.FixedTimeEquals`. Accept the current and the previous secret.
- Check that the `MerchantID` on an Advice matches ours.
- Webhook authentication runs in the **Api**; the inbox store is in Infrastructure.
- **Persist to the inbox before returning `200`.** Return `200` for duplicates too. Return `401` only for failed authentication.
- Dedupe keys: `transactionUUID` (Transaction Status); `TransactionID|RequestType|ResponseCode|SystemsTraceAuditNumber` (Advice).
- Transaction Status webhooks identify the payment by **`rrn` (the first 12 characters of `OrderNumber`)**, not by `TransactionId`.

**Acme request details**
- Money is `long` in minor units. Always send `CurrencyCode` (default `ZAR`).
- `CardAcceptorName` is exactly 40 characters, space-padded, ASCII only (transliterate accents). For FNB: positions 1–23 are `Facilitator*SubMerchant` with the asterisk only at position 4, 8 or 13; 24–36 city (truncate to 13); 37–38 first two characters of the region; 39–40 country.
- `OrderNumber` is alphanumeric, 12 characters (`ZP` + 10 digits from `order_number_seq`).
- `TransactionDateTime` is SAST without an offset: convert with a **fixed +02:00 offset**. Store everything as UTC.
- `CardOnFileScenario` is `CIT`, `Channel` is `App`, `PaymentService` is `CardNotPresent`.

**Acme calls**
- Only the **Worker** calls Acme. The API never does.
- All Acme calls (submissions **and** reconciler queries) share one rate limiter set to `ACME_MAX_REQUESTS_PER_SECOND`. That value is **this instance's share** of Acme's 20 rps; one Worker runs (ADR-005).
- Honour `Retry-After` on `429`. Retry only on `429` and `5xx`. Never retry a `4xx` other than `429`.

## 5. Architecture rules

### Project ownership

- Each project is responsible for its own purpose. **Things that belong together live in the same project.**
- **Never start something in one project and finish it in another.** A feature's pieces are not split across layers for the sake of it.
- A project only offers **ways in** (its public registration call and the interfaces it implements) for the next project to consume. **The consuming project never configures another project's internals.**

| Project | Owns | May reference | Must not reference |
|---|---|---|---|
| `Domain` | Entities, outcomes (union types), pure domain rules (`PaymentStateMachine`) | nothing | any other project, EF Core, ASP.NET Core |
| `Application` | App-facing request and response models, service interfaces (ports), application exceptions, request validation | `Domain` | EF Core, Npgsql, ASP.NET Core, `Infrastructure` |
| `Infrastructure` | **Everything to do with the database** (`PaymentsDbContext`, entity configurations, migrations, database-backed service implementations), the Acme client and its wire models, outbox and inbox stores, configuration options, observability | `Application`, `Domain` | `Api`, `Worker`, `Migrator` |
| `Api` | HTTP endpoints, webhook authentication (Basic auth and HMAC signature checks), error handling | `Application`, `Infrastructure` | `AcmeClientService` (the API never calls Acme); no direct database access |
| `Worker` | Background services (outbox relay, inbox processor, reconciler) and the heartbeat. **The only process that calls Acme.** | `Application`, `Infrastructure` | `Api`; no direct database access |
| `Migrator` | Running migrations and seed data | `Infrastructure` | `Api`, `Worker` |
| `Acme.Stub` | The Acme stand-in | nothing | **any** project in this solution (it shares no code by design) |

"No direct database access" for Api and Worker means they never use `PaymentsDbContext` themselves; they call service interfaces from Application, implemented in Infrastructure. These rules are enforced by `tests/Zapper.Payments.ArchitectureTests`. **Do not weaken a test to make code pass.**

### Placement

- **App-facing request and response models** live in `Zapper.Payments.Application`, beside the services that use them. Not in the Api project.
- **Acme wire models** live with the Acme client in `Zapper.Payments.Infrastructure`, under `Models/Acme/Contracts`.
- **`PaymentsDbContext`, `IEntityTypeConfiguration<T>` classes, migrations and database-backed services** live in `Zapper.Payments.Infrastructure`. Application holds only models and service interfaces.
- **Pieces used by one host live with that host:** background services and the heartbeat in Worker, webhook authentication and signature checks in Api, seed data in Migrator.
- **`Acme.Stub/Contracts`** has two folders, `Payments` and `Webhooks`; each type sits in the matching one. The demo-control `TriggerStatus` records sit under `Contracts/Webhooks`.
- **C# 15 union types** live only in `Domain/Outcomes`, with each case record in its own file beside the union.

### Folder layout

Every project is laid out by **kind first, then feature**: `<Kind>/<Feature>/<Type>.cs`, e.g. `Services/Payments/PaymentReconcilerService.cs`. A folder exists only where the project has that kind of type.

| Folder | Holds | Naming |
|---|---|---|
| `Services` | Injected classes that do the work. Each has an interface, and consumers depend on the interface | `…Service`, `I…Service` |
| `Interfaces` | Service interfaces (in `Application`, the ports) | `I…Service` |
| `Helpers` | Static classes that support a service: mappers, calculators, keys, extension methods | `…Helper`; no interface |
| `Models` | Records and other data carriers. Acme wire records are in `Models/Acme/Contracts` | Requests and responses end in `Request` and `Response` |
| `Enums` | Enums only | |
| `Constants` | Public constants, retry limits and delays. A private value used by one class stays in that class | `…Constants` (`ProblemTypes` excepted) |
| `Exceptions` | Exception classes | `…Exception` |
| `Options` | Bound configuration classes | `…Options`, `…Settings` |
| `DependencyInjection` | Internal registration classes. A project's public `<Area>DependencyInjection` stays at its root | `…DependencyInjection` |
| `Handlers` | Framework pipeline handlers | `…Handler` |

Host-specific folders: `Endpoints` (Api, Stub), `Workers` (Worker hosted services, which keep `…Worker` or `…Service`), `Persistence` and `Observability` (Infrastructure), `Seed` (Migrator). `Domain` keeps `Entities`, `Outcomes` and `Payments` (`PaymentStateMachine`). A constant or enum is declared in one project only; `Acme.Stub` is exempt because it shares no code.

### Patterns we use

- **Entities are property bags** (`Domain/Entities`): public get/set properties only, no methods, no attributes. Mapping lives in `IEntityTypeConfiguration<T>` classes in `Infrastructure/Persistence/Configurations`.
- **Domain logic is pure and static**, in `Domain`. No I/O, no clock calls, no logging.
- **`PaymentsDbContext` is used directly** by the database-backed services in Infrastructure. No interface over the context, no repositories, no unit of work. Application's service interfaces describe use cases, not data access.
- **DTOs are `record`s.** Each boundary has its own request and response models: app (`Application`), Acme (`Infrastructure/Models/Acme/Contracts`), stub (`Acme.Stub/Contracts`). Mapping is explicit, hand-written methods.
- **Outbox and inbox are hand-built.** Stores live in Infrastructure; the processing loops live in Worker. Rows are claimed with `FOR UPDATE SKIP LOCKED` and a lease (`LockedBy`, `LockedUntil`).
- **Optimistic concurrency** uses Postgres `xmin` (`uint Version` + `IsRowVersion()`). **Every write that touches a payment runs inside `ConcurrencyRetryHelper.ExecuteAsync`**: the whole unit (load, the caller's changes, `PaymentProjectionUpdaterService.ApplyAsync`, `SaveChangesAsync`) runs in the EF execution strategy and one transaction, and is re-run from the start on an `xmin` conflict (max 3 attempts). **Never call Acme or any other external system inside it.** If it still fails, Infrastructure throws `ConcurrencyConflictException`, which the Api maps to `409` ProblemDetails.

### Patterns we do not use

- No repositories, no unit of work, no `I*DbContext` interfaces.
- No MediatR, no AutoMapper, no MassTransit, no CQRS framework.
- No `appsettings*.json` files.
- No Aspire, no infrastructure as code (out of scope).

## 6. Wiring, files and naming

### Wiring

- **One registration call per project:** `AddApplication()`, `AddInfrastructure()`, `AddApi()`, `AddWorker()`. The Api also maps its endpoints through `MapApi()`.
- Hosts (`Program.cs`) keep only HTTP or process concerns and call these entry points. A host never registers another project's internal services itself.
- Only hosts that call Acme pass `AddInfrastructure(withAcmeClient: true)`, so no other host needs the Acme API key. Today that is the Worker only.

### Files and naming

- **One type per file, in every project:** classes, records, interfaces, enums and unions. The file is named after its type.
- **Namespaces follow folders**, e.g. `Acme.Stub.Contracts.Payments`.
- Names are specific enough that a reader knows what the file does without opening it (`PaymentAdviceSignatureVerifier`, not `Verifier`).
- Classes that hold service registrations are named **`<Area>DependencyInjection`** (`ApplicationDependencyInjection`, `InfrastructureDependencyInjection`, `ApiDependencyInjection`, `WorkerDependencyInjection`). **Never `<Area>Extensions`.**
- Extension methods that register nothing stay out of `DependencyInjection` files and go in a class named for what they extend (e.g. `GetAppPaymentId` in `HttpContextExtensions`).

## 7. Coding conventions

- .NET 11, C# 15. Settings come from `Directory.Build.props`; package versions only from `Directory.Packages.props`. **Never put a version in a `.csproj`.**
- File-scoped namespaces; classes `sealed` unless designed for inheritance; nullable enabled; warnings are errors.
- Async all the way, with a `CancellationToken` on every async method. Never block on async code.
- **Time comes from `TimeProvider`.** `DateTime.Now/UtcNow` and `DateTimeOffset.Now/UtcNow` are banned (see `BannedSymbols.txt`).
- Internal IDs use `Guid.CreateVersion7()`.
- **Minimal API** with typed results. Endpoints live in static classes in `Api/Endpoints` (`MapPaymentEndpoints`, …).
- **Every failure returns ProblemDetails.** Unhandled exceptions go through `GlobalExceptionHandler` (`IExceptionHandler`); never leak stack traces or internal messages.
- Request validation rules belong to Application, on the request records; the Api enables the built-in Minimal API validation that runs them.
- OpenAPI is generated and served with Scalar at `/scalar`. Add response examples for `202`, `200`, `409` and ProblemDetails.

## 8. Configuration

- **Environment variables only**, flat `UPPER_SNAKE` names (see `.env.example`). Bind them into typed options in `Infrastructure/Options` with `ValidateDataAnnotations()` and `ValidateOnStart()`.
- A new setting means: add it to the options class, to `.env.example`, to `docker-compose.yml` for the services that need it, and to the table in `SOLUTION.md`.
- **Never commit real secrets.** Local defaults are test values only.

## 9. Logging and telemetry

- Use `ILogger` with structured message templates. Never use string interpolation in log calls.
- Put `AppPaymentId`, `TransactionId` and `OrderNumber` in the log scope wherever a payment is being handled.
- **Never log** card tokens, customer emails, API keys, passwords, secrets or full request bodies. The `acme_interactions` audit table stores **redacted** bodies only.
- Use `Telemetry.ActivitySource` for spans and `Telemetry.Meter` instruments for metrics. Store the W3C `traceparent` on outbox and inbox rows and restore it when processing, so a payment's trace survives the outbox.
- Health checks never depend on Acme. `/health/ready` checks the database only.

## 10. Testing

- **NUnit** for all tests. **Moq (≥ 4.20.2)** only for non-database ports such as `IAcmeClientService`. Use `FakeTimeProvider` for time.
- **Never mock `PaymentsDbContext`, and never use the EF in-memory provider.** Anything touching the database runs against Testcontainers PostgreSQL in `Zapper.Payments.IntegrationTests`.
- State machine behaviour is covered by **FsCheck property tests**: any ordering or duplication of the same events must produce the same final state.
- Architecture tests check that Application stays free of EF Core, Npgsql, ASP.NET Core and Infrastructure, and that Api and Worker do not access the database directly. The one-type-per-file rule is not tested; it is checked in review.
- Mandatory tests: the HMAC worked example from the brief's appendix; `CardAcceptorName` for FNB (padding, truncation, asterisk position, accents); concurrent submissions of the same `AppPaymentId` produce exactly one payment and one outbox row.
- Every test carries `[Property("Req", "REQ-xx")]` where a requirement applies.
- Test names: `Method_Scenario_ExpectedResult`.

## 11. Commands

```bash
dotnet build                                   # must produce zero warnings
dotnet test                                    # all tests (Docker needed for integration tests)
dotnet test tests/Zapper.Payments.UnitTests
dotnet test tests/Zapper.Payments.ArchitectureTests

cp .env.example .env                            # once; compose needs the secrets
docker compose up --build --wait               # postgres → migrator → api → acme-stub → worker
docker compose down -v                         # stop and remove data
./demo.sh                                      # runs the required scenarios end to end

dotnet ef migrations add <Name> \
  --project src/Zapper.Payments.Infrastructure \
  --startup-project src/Zapper.Payments.Migrator \
  --output-dir Persistence/Migrations
```

Scalar: `http://localhost:5080/scalar` · Stub: `http://localhost:5090`

## 12. Definition of done

A task is done only when all of these are true:

- [ ] `dotnet build` passes with zero warnings.
- [ ] Unit, integration and architecture tests pass.
- [ ] New behaviour has tests tagged with requirement IDs.
- [ ] The spec item is ticked; any change of plan is recorded in `ai/decision-log.md`.
- [ ] New settings are wired through options, `.env.example` and `docker-compose.yml`.
- [ ] No secrets, tokens or emails appear in logs or committed files.
- [ ] `docker compose up --build --wait` still brings every service up healthy.
- [ ] Every new type is in its own file, named after the type, in the project that owns it (section 5).
- [ ] Nothing has been committed; a suggested commit message has been added to `ai/commit-notes.md`.

## 13. When unsure

Stop and ask rather than guess. In particular, ask clarifying questions **before any restructuring** (moving types between projects or folders, renaming files, changing registration entry points), and ask before: changing a spec, adding a package, changing the database schema outside the current spec item, changing a public API contract, or relaxing any rule in this file.
