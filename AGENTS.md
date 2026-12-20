# Agent guide

## Project purpose
A payments integration service for Zapper, a payment facilitator. The Zapper app submits a payment for a customer and a
sub-merchant. The service looks up the stored card token and sub-merchant details, submits the payment to Acme Pay (a
fictional gateway, simulated by `src/Acme.Stub`), keeps a local record and keeps it correct as Acme sends approvals,
declines, reversals and refunds. Acme is slow (up to 30 s), rate-limited (20 rps per account), sends duplicate and
out-of-order notifications, and `TransactionStatus: Success` does **not** mean approved.

Use British English in prose, comments and docs.

## Workflow
- Read the relevant spec in `ai/specs/` before coding.
- Turn acceptance criteria into failing tests first.
- Never change a spec silently: propose, then record in `ai/decision-log.md`.
- Tag every test with its requirement ID: `[Property("Req", "REQ-xx")]`.

## Domain invariants (hard rules)
- Approved only when `ResponseDetail.Code == "00"` / `ResponseCode == "00"`. `TransactionStatus` reports what the gateway
  did, not the bank's decision.
- Never generate a new `TransactionID` for a resend. Before resending an outbox row older than 24 h, query Acme first.
- On timeout, mark `Unknown` and resolve via the transaction query endpoint; never resubmit blindly.
- Never charge late: an unsent outbox row past `ExpiresAt` becomes `Failed`.
- Payment state is derived from `payment_events`; never overwrite status from a single message without the state machine.
- HMAC is computed over the **exact raw request bytes**; read the body before model binding.
- Persist inbound webhooks to the inbox before returning `200`; return `200` for duplicates too.
- Anomalies (refund > authorised, refund on a decline, sync vs Advice disagreement) become `RequiresAttention`; never
  throw on upstream data.
- Money is `long` minor units; always send `CurrencyCode`.
- Times come from `TimeProvider` and are stored as UTC; Acme's SAST uses a fixed +02:00 offset.
- Never log card tokens, e-mail addresses or secrets. Log scopes carry `AppPaymentId`, `TransactionId`, `OrderNumber`.

## Architecture rules

| Project | References |
|---|---|
| Domain | none |
| Application | Domain (EF Core and EF Core Relational only; no Npgsql, ASP.NET Core or Infrastructure) |
| Infrastructure | Application, Domain |
| Api | Application, Infrastructure (never calls Acme) |
| Worker | Application, Infrastructure (the only process that calls Acme) |
| Migrator | Infrastructure |
| Acme.Stub | none |

- Entities are property bags. DTOs are records, with separate request and response models per boundary.
- Use `PaymentsDbContext` directly: no repositories.
- Only `Infrastructure/Acme` uses Acme contracts. `Acme.Stub` shares no code.
- C# union types stay in `Domain/Outcomes`.

## Coding conventions
Minimal API typed results; ProblemDetails for all failures; options validated on start; environment variables only (no
`appsettings*.json`); file-scoped namespaces; `sealed` by default; async all the way with `CancellationToken`; package
versions only in `Directory.Packages.props`.

## Testing
NUnit, with Moq at ports only. Never mock `DbContext`; use Testcontainers for persistence. FsCheck for state machine
properties.

## Commands
```bash
dotnet build
dotnet test                      # integration tests need Docker
docker compose up --build
./demo.sh
dotnet ef migrations add <Name> --project src/Zapper.Payments.Infrastructure \
  --startup-project src/Zapper.Payments.Migrator --output-dir Persistence/Migrations
```

## Definition of done
Builds with zero warnings, all tests pass, the spec item is ticked and the decision log is updated if anything changed.
