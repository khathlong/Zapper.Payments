# 06 — Daily payment summary

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-30, REQ-31, ACME-16, ACME-17, DEC-10, DEC-15 |
| **Depends on** | 05 (projection and events) |
| **Implementation order** | 7th |
| **Last updated** | 2026-12-21 (revised after spec review and recheck) |

## 1. Purpose

A per-day summary for merchant settlement: for each sub-merchant and currency, the number and value of approved payments, declined payments, reversals and refunds. Provided two ways from **one SQL source**: an API endpoint and a query that runs directly in `psql` (REQ-31).

## 2. Decisions (ADR-004)

| Question | Decision | Why |
|---|---|---|
| Which calendar day? | The **SAST** day: `[date 00:00 +02:00, date+1 00:00 +02:00)` | Zapper, its merchants and Acme's timestamps are SAST |
| Which timestamp? | When it **happened at Acme** (`OccurredAt`); our receive time only if Acme gave none | A late or redelivered notification must not move money to another day |
| A refund days after the payment? | Counted on the **refund's day** only | Settlement moves money on the day the event happens |
| Approved value? | The **authorised** amount | What the bank actually authorised (ACME-17) |
| Declined value? | The **requested** amount | Nothing was authorised |
| Adjustments on payments that were never approved? | **Not counted** (Q-03, G-06) | The state machine does not apply them; counting them would reduce what a merchant is owed |
| A payment with both a reversal and a refund? | Both counted; the payment is already flagged `refund-and-reversal` and appears in `AttentionCount` | Report what happened, and make it visible |
| Unresolved payments? | Not counted as approved or declined; shown as `UnresolvedCount` | Settlement must know the day is not final |
| Approved, but the authorised amount not yet confirmed? | Counted as **unresolved**, not approved, until a synchronous or query result confirms the amount (DEC-15) | Never settle on an amount we have not confirmed |
| Net value? | `ApprovedValue − ReversalValue − RefundValue` | Answers "what do we owe this merchant?" |

Figures are **gross by event**: a payment approved and refunded on the same day appears in both columns.

Re-running a past day can change its figures if a late notification changes an outcome. The report is a point-in-time view; SOLUTION.md recommends settling a day only after a buffer.

## 3. Definitions (window = the SAST day, as UTC bounds)

"Confirmed approval" means `payments.status` in `Approved`, `PartiallyRefunded`, `Refunded`, `Reversed` **and** `AuthorisedAmount IS NOT NULL`.

| Column | Rule |
|---|---|
| `ApprovedCount`, `ApprovedValue` | Payments with a confirmed approval and `OutcomeAt` in the window. One per payment. Value = `SUM(AuthorisedAmount)`. |
| `DeclinedCount`, `DeclinedValue` | Payments with `Status = Declined` and `OutcomeAt` in the window. Value = `SUM(Amount)`. |
| `ReversalCount`, `ReversalValue` | `Reversed` events with `OccurredAt` in the window, **joined to a payment with a confirmed approval**. Value = `SUM(event Amount)`. |
| `RefundCount`, `RefundValue` | `Refunded` events with `OccurredAt` in the window, **joined to a payment with a confirmed approval**. Each partial refund counts. |
| `UnresolvedCount` | Payments with `CreatedAt` in the window and either `Status` in `Pending`, `Submitted`, `Unknown`, or an approved status with `AuthorisedAmount IS NULL` (unconfirmed). |
| `AttentionCount` | **Distinct** payments contributing to any column of this row with `RequiresAttention = true`; each payment counted once (G-22). |
| `NetValue` | `ApprovedValue − ReversalValue − RefundValue`. |

`ReversalNotApplied`, `RefundNotApplied` and `Anomaly` events never count; invalid adjustment amounts are recorded as `Anomaly` (spec 03), so they never reach a total.

Grouped by `SubMerchantId`, `TradingName`, `CurrencyCode`. A group is returned when **any** count is non-zero, including a group with only unresolved payments (G-22). Ordered by `SubMerchantId`, then `CurrencyCode`. `Failed` payments do not appear.

## 4. One SQL source

`docs/sql/daily-summary.sql` is the single source of the query.

- PostgreSQL with one `psql` variable, `:'report_date'`, so a reviewer can run it directly:

  ```bash
  docker compose exec -T postgres \
    psql -U payments -d payments -v report_date=2026-12-20 < docs/sql/daily-summary.sql
  ```

- Window bounds: start = `((:'report_date')::date::timestamp - interval '2 hours') AT TIME ZONE 'UTC'`, end = start `+ interval '1 day'`. `AT TIME ZONE 'UTC'` gives a `timestamptz` regardless of the session's time zone and needs no regional zone names.
- Written as commented CTEs (`approved`, `declined`, `reversals`, `refunds`, `unresolved`, `attention`) joined on the group key.
- Embedded in `Zapper.Payments.Infrastructure` (`<EmbeddedResource Include="../../docs/sql/daily-summary.sql" LogicalName="DailySummary.sql" />`). `DailySummaryService` replaces `:'report_date'` with the parameter `@report_date` and runs it with `SqlQueryRaw<DailySummaryRow>`. Values are never concatenated into SQL.

### Container build (F-02)

`.dockerignore` excludes `docs/`, and the Dockerfiles copy only `src/`, so the embedded file would be missing in every image that builds Infrastructure (Api, Worker, Migrator). This spec therefore also:

- adds `!docs/sql/` to `.dockerignore` (after the `docs/` line);
- adds `COPY docs/sql/ docs/sql/` before the `dotnet restore`/`publish` steps in the Api, Worker and Migrator Dockerfiles.

## 5. Placement

| Piece | Project / folder |
|---|---|
| `DailySummaryResponse`, `DailySummaryLine` (**replace** the existing shells: `…Amount` → `…Value`; add `TradingName`, `NetValue`, `UnresolvedCount`, `AttentionCount`) | `Application/Reporting` |
| `IDailySummaryService` | `Application/Reporting` |
| `DailySummaryService`, `DailySummaryRow` | `Infrastructure/Reporting` |
| `ReportEndpoints` | `Api/Endpoints` |
| The query | `docs/sql/daily-summary.sql` (embedded) |

## 6. Endpoint

`GET /reports/daily-summary?date=2026-12-20`

| Situation | Response |
|---|---|
| Valid date | `200` with `DailySummaryResponse` |
| Missing or invalid date | `400` ValidationProblemDetails |
| No activity, or a future date | `200` with empty `lines` |

```json
{
  "date": "2026-12-20",
  "timeZone": "SAST (UTC+02:00)",
  "generatedAt": "2026-12-21T14:02:11.120Z",
  "lines": [
    {
      "subMerchantId": "ZAP0004182",
      "tradingName": "Cafe del Sol",
      "currencyCode": "ZAR",
      "approvedCount": 12, "approvedValue": 48250,
      "declinedCount": 2,  "declinedValue": 7999,
      "reversalCount": 1,  "reversalValue": 1999,
      "refundCount": 1,    "refundValue": 500,
      "netValue": 45751,
      "unresolvedCount": 0,
      "attentionCount": 0
    }
  ]
}
```

All values are `long` minor units.

## 7. Observability

Span `reports.daily_summary` (tags `report.date`, `report.lines`); `Information` log with the date, line count and duration.

## 8. Acceptance criteria

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | Approved, declined, reversed and refunded payments for two sub-merchants on one day give the correct counts and values per sub-merchant. | REQ-30 |
| AC-02 | A payment approved at 23:30 SAST on 20 December (21:30 UTC) counts on 20 December, not 21. | DEC-10 |
| AC-03 | Approved on day 1, refunded on day 3: approved on day 1 only, refund on day 3 only. | DEC-10, ACME-16 |
| AC-04 | Two partial refunds on one day: refund count 2, summed value. | ACME-16 |
| AC-05 | A partially authorised payment (1000 of 1999), whose Advice carried 1999, contributes 1000 to `ApprovedValue`. | ACME-17, G-01 |
| AC-06 | A duplicate Advice does not double-count the approval. | REQ-16 |
| AC-07 | `Failed` payments do not appear; `Unknown` payments created that day appear only in `UnresolvedCount`, and a group with only those is returned. | REQ-30, G-22 |
| AC-08 | The endpoint, and the SQL file run with `psql` inside the Testcontainers PostgreSQL instance, return identical figures. | REQ-31, T-11 |
| AC-09 | A missing or malformed `date` returns `400`. | REQ-31 |
| AC-10 | One sub-merchant with payments in two currencies (inserted directly) gives two lines. | REQ-30 |
| AC-11 | A refund event on a `Declined` payment, and one on an `Unknown` payment, do not change any column. | G-06 |
| AC-12 | A payment with both a reversal and a refund appears in both columns and is counted once in `AttentionCount`. | Q-03, G-22 |
| AC-13 | `docker compose build` succeeds for api, worker and migrator with the embedded SQL. | F-02 |
| AC-14 | An approved payment with `AuthorisedAmount` null counts only in `UnresolvedCount`; once confirmed, it moves to `ApprovedCount` with the confirmed value. A refund on it counts only after confirmation. | DEC-15, N-01 |

## 9. Tests

- **Integration (Testcontainers):** seed payments and events directly around day boundaries; AC-01 to AC-12. AC-08 runs `psql -v report_date=… -f` via `ExecAsync` in the PostgreSQL container and compares the output with the endpoint.
- **Unit:** placeholder substitution in `DailySummaryService`.
- **Build check:** AC-13 in CI (`docker compose build`).

## 10. Resolved decisions

Decided by the user on 2026-12-21.

| Question | Decision |
|---|---|
| Day on which reversals and refunds count | Their own date only. |
| `NetValue` | Kept. |
| Unapplied adjustments; reversal and refund on one payment (Q-03) | Unapplied ones excluded; both counted on one payment, which is flagged. |

## 11. Implementation checklist

- [x] `docs/sql/daily-summary.sql` with commented CTEs and the `psql` variable
- [x] `.dockerignore` and the three Dockerfiles updated for `docs/sql/`
- [x] Embedded resource; `DailySummaryRow`, `DailySummaryService`
- [x] Replace the shells; `IDailySummaryService`
- [x] `ReportEndpoints` in `MapApi()`, with an OpenAPI example
- [x] `docker compose build` added to CI
- [x] Integration tests, REQ-tagged
- [x] Suggested commit message in `ai/commit-notes.md`
