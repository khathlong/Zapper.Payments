---
name: persistence-conventions
description: EF Core and PostgreSQL rules for this repository. Use when changing entities, configurations, migrations or anything that reads or writes the database.
---

# Persistence conventions

- Entities in `Domain/Entities` are property bags. Mapping lives in `Application/Persistence/Configurations` (provider-agnostic APIs only).
- Services take `PaymentsDbContext` directly. No repositories, unit of work or context interface.
- Concurrency: `uint Version` with `IsRowVersion()` (Postgres `xmin`). Wrap load-apply-save in `ConcurrencyRetry.ExecuteAsync`.
- `EnableRetryOnFailure` is on: an explicit transaction must run inside `Database.CreateExecutionStrategy().ExecuteAsync(...)`.
- Idempotency comes from unique constraints: `payments.app_payment_id`, `inbox_messages(source, dedupe_key)`,
  `payment_events(payment_id, source_event_key)`. Handle the violation; do not check-then-insert.
- `payment_events` is append-only: never update or delete.
- New migration (set `PAYMENTS_DB_CONNECTION` to any well-formed value first):

```bash
dotnet ef migrations add <Name> --project src/Zapper.Payments.Infrastructure \
  --startup-project src/Zapper.Payments.Migrator --output-dir Persistence/Migrations
```

- Persistence tests use Testcontainers PostgreSQL. Never mock `DbContext` or use the in-memory provider.
