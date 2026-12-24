---
name: persistence-conventions
description: EF Core and PostgreSQL rules. Use when changing or querying anything stored - entities, configurations, migrations, raw SQL, any write to a payment or payment event, outbox or inbox claiming, concurrency conflicts, seeding, or database tests.
---

# Persistence conventions (spec 05 §7, ADR-003; the code may not have caught up with the specs yet)

## Layout
- Entities (`Domain/Entities`): property bags, no methods or attributes. Mapping: `IEntityTypeConfiguration<T>` in
  `Infrastructure/Persistence/Configurations`.
- `PaymentsDbContext`, migrations and database-backed services live in Infrastructure and use the context directly.
  No repositories, unit of work abstraction or context interface. Api and Worker call Application service interfaces.
- Money is `long` minor units; times are UTC from `TimeProvider`; IDs are `Guid.CreateVersion7()`.

## Every write to a payment: one unit of work
```csharp
await ConcurrencyRetryHelper.ExecuteAsync(db, async ct =>
{
    // load fresh and tracked → caller's changes → projectionUpdater.ApplyAsync(payment, newEvents, ct)
    // → db.SaveChangesAsync(ct)
}, ct);
```
- `ConcurrencyRetryHelper` runs in the execution strategy (`EnableRetryOnFailure` is on), clears the change tracker, opens
  one transaction and re-runs the **whole** delegate on an `xmin` conflict or a `23505` on
  `(payment_id, source_event_key)` only; 3 attempts, then `ConcurrencyConflictException` (409).
- **Never call Acme or anything external inside it.**
- `PaymentProjectionUpdaterService.ApplyAsync` owns no transaction: skips stored keys, derives from stored **plus new**
  events, copies the projection, sets `UpdatedAt`, and sets a null `NextReconcileAt` when a query is needed (`Unknown`,
  or approved with no authorised amount). Never set `Payment.Status` yourself.
- Both are `internal`. The Migrator seeds through `IHistoricPaymentSeederService`.
- `xmin`: `uint Version` with `IsRowVersion()`.

## Events
`payment_events` is append-only: never update or delete. Build keys with `EventKeyHelper` (over 100 characters → `h:` + SHA-256):

| Source | Key |
|---|---|
| System | `created`, `submitted:{attempt}`, `unknown:{reason}:{attempt}`, `expired`, `failed:{reason}` |
| System anomaly | `anomaly:{reason}:{related key or "payment"}` |
| Sync response / reconciler | `sync:{attempt}` / `rttq:{responseCode}` |
| Payment Advice / Transaction Status | `advice:{dedupe key}` / `status:{transactionUUID}` |

## Uniqueness, queues and SQL
- Unique constraints are the guarantee (`app_payment_id`; inbox `(source, dedupe_key)` via `ON CONFLICT DO NOTHING`);
  a prior lookup is never enough on its own.
- Claim outbox, inbox and reconciliation rows with `FOR UPDATE SKIP LOCKED`; commit the claim before processing. The
  reconciliation claim writes `payments`, so it runs inside `ConcurrencyRetryHelper`.
- Audit rows (`acme_interactions`) use their own short transaction and store redacted bodies.
- Raw SQL takes parameters, never concatenation. The daily summary is `docs/sql/daily-summary.sql`.

## Migrations, in this order
`AddStateMachineFields` (05) → `AddStoredCardToPayment` (01) → `AllowNullAcmeRequestBody` (02) →
`AddDispatchAndReconcileFields` (04) → `AddInboxProcessingFields` (03). Any other schema change: ask first.

Set `PAYMENTS_DB_CONNECTION` to any well-formed value, then:
```bash
dotnet ef migrations add <Name> --project src/Zapper.Payments.Infrastructure \
  --startup-project src/Zapper.Payments.Migrator --output-dir Persistence/Migrations
```

## Tests
**Testcontainers PostgreSQL only**, in `IntegrationTests`. Never mock `PaymentsDbContext` or use the in-memory provider.
