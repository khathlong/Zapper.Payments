# Response to the specification recheck, 2026-12-21

Recheck: `ai/reviews/2026-12-21-spec-recheck.md`. All findings accepted. The user decided N-01 and N-04; the rest follow the reviewer's suggestions.

| Finding | Severity | Resolution | Fixed in |
|---|---|---|---|
| G-01 / N-01 Partial authorisation settled at the full amount | Blocker | **User decision:** no fallback to the Advice amount. `AuthorisedAmount` stays null until a synchronous or query result confirms it; the reconciler queries approved payments without it; the app sees `null`; the summary counts the payment as unresolved; adjustments are held until confirmed. Stub trigger `7779` reproduces it. | 05 §6.4, §6.5, §7; 04 §5.2, AC-15; 06 §2, §3, AC-14; 01 §4; 07 §4, AC-09; 08 scenario 9; DEC-15 |
| N-02 Column used before it exists | Blocker | `NextReconcileAt` moved to `AddStateMachineFields` | 05 §8; 04 §7 |
| N-03 Connection never opens | Blocker | Mapped to `NotSent`; AC and unit test | 02 §7, AC-13; 04 AC-04; 07 §4 |
| N-04 `NotSent` after a possible send | Blocker | **User decision:** restore D-13. A call returns `NotSent`, `Misconfigured` or `Rejected` only if no attempt within it could have reached Acme; otherwise `Unknown`. | 02 §7, AC-14; 04 AC-16; DEC-18 |
| N-05 Migrator cannot reach internal types | Blocker | Public Application port `IHistoricPaymentSeeder`, implemented in Infrastructure | 07 §2, §6; 05 §3 |
| N-06 Retries ignore expiry | Should fix | Client checks `ExpiresAt` before every attempt | 02 §7, AC-15 |
| N-07 Stuck-`Submitted` sweep ignores backoff | Should fix | Condition also checks `next_reconcile_at` | 04 §5.2 |
| N-08 Leftover table in 00 | Should fix | Deleted | 00 |
| N-09 Demo polling and timeouts | Should fix | Poll until the expected state; 150 s for hang scenarios; wait for Advice processing | 08 §2, §3 |
| N-10 Two sets of seeded customers | Should fix | New customers replace the old four | 07 §6 |
| N-11 Limiter capacity and order | Should fix | Token limit 1, 50 ms replenishment; pipeline order stated | 02 §8 |
| N-12 Unsaved events and duplicate keys | Should fix | `Derive` gets stored + new events; `23505` on the event index re-runs the unit | 05 §7, AC-15 |
| N-13 Stub tests | Should fix | Fake receiver; `AcmeStubEntryPoint`; project reference | 07 §2, §7, §8 |
| N-14 Lease against expiry | Minor | Lease ≥ total timeout + 15 s (default 90 s); production resolves crashed attempts by query; AC-07 uses a short test lease | 04 §4.4 |
| N-15 Duplicate decision numbers | Minor | Renumbered by the apply session (see prompt) | `ai/decision-log.md`, `ai/commit-notes.md` |
| N-16 DEC-15–17 without AC | Minor | Added to "Covers" and tagged ACs | 01, 03, 04, 05, 06 |
| N-17 Missing `ResponseCode` parked too early | Minor | Only `TransactionID`/`transactionUUID` required for the key | 03 §4.1, AC-11 |
| N-18 Add and rename `NotFoundAttempts` | Minor | Rename only | 03 §6 |
| N-19 Reconciler claim outside `ConcurrencyRetry` | Minor | Claim runs inside it | 04 §5.2 |
| N-20 Rows that throw before sending | Minor | `ClaimCount` cap of 10 | 04 §4.2, §4.3, §7, AC-17 |
| N-21 Stub memory and unknown IDs | Minor | "Nothing sent" proven from our audit table; unknown ID returns zeros | 04 AC-04; 07 §5; 08 scenario 10 |
| N-22 Redelivery and rate limit in the stub | Minor | Optional `transactionUuid`; stub enforces 20 rps | 07 §4, §5 |
| N-23 "Rejected or ignored" | Minor | Ignored | 01 §4, AC-11 |
| C-01 note: signature change | — | Stated in spec 05 | 05 §3 |
| V-02 note: wording | — | "Verified by" described as a note in "Covered by" | 00 |
