# Response to the specification review, 2026-12-21

Review: `ai/reviews/2026-12-21-spec-review.md`. Every finding was accepted. The user decided Q-01 to Q-10 (decision log D-17 to D-26); the remaining fixes follow the reviewer's suggestions unless noted. "Fixed in" names the spec section that now holds the fix.

## Blockers

| Finding | Resolution | Fixed in |
|---|---|---|
| G-01 Advice overwrites partial authorisation | Advice amount treated as requested; authorised amount from sync/query; mismatch flagged; AC added | 05 §6.4, 03 §5.2, AC 05-12, 03-14, 06-05 |
| G-02 Advice erases cardholder message | Precedence decides status only; each field from the highest-ranked event that has it | 05 §6.3, AC 05-13, 03-15 |
| G-03 Charge after expiry | Never submit after expiry; query only | 04 §4.3 step 3, AC 04-05 |
| G-04 Missing columns for last send and attempts | `SubmittedAt` renamed `LastSentAt`; `ReconcileAttempts` added | 04 §7 |
| G-05 Shared transaction and retry | `ConcurrencyRetry` runs the whole unit in the execution strategy; updater enlists | 05 §7, AC 05-15 |
| G-06 Unapplied adjustments in summary | Adjustments joined to approved payments only | 06 §3, AC 06-11 |
| A-01 Acme contracts outside `Infrastructure.Acme` | Mapper and key reader moved to `Infrastructure/Acme`; test unchanged | 03 §3 |
| C-01 `IAcmeClient` location | Application port taking domain entities (Q-04) | 02 §3, 05 §3 |
| F-01 Transliteration does nothing | Explicit character map; fourth golden example | 02 §6 |
| F-02 Docker build misses embedded SQL | `.dockerignore` exception and `COPY docs/sql/` | 06 §4, AC 06-13 |
| T-01 Hang equals timeout | Hang configurable, always above the timeout; tests 5 s vs 2 s | 07 §3, 04 §9 |

## Should fix

| Finding | Resolution | Fixed in |
|---|---|---|
| V-01 Behaviour IDs without AC | ACs added or tagged: REQ-15, 26, 27, 28; ACME-11; DEC-01, 02, 03, 11, 12 | 01 AC-01/05/11/12, 02 AC-12, 03 AC-01/16, 05 AC-03/15/16 |
| V-03 ADRs cited but missing | ADR-001 to ADR-005 written | `docs/adr/` |
| C-02 Duplicate verifier classes | Keep `Api/Security` names (Q-05) | 03 §3 |
| C-03 `WorkerOptions` location | Stays in Worker; values passed as parameters | 04 §3 |
| C-04 Worker class names | Renamed to `…Worker` (Q-05) | 03 §3, 04 §3 |
| C-05 `Retry-After` cap | Above 5 s: no pipeline retry, `NotSent(Retry-After)` | 02 §7, §8, AC 02-07 |
| A-02 Dedupe key in the Api | `IWebhookInbox` takes raw bytes; key read in `Infrastructure/Acme` | 03 §3, §4.1 |
| A-03 Registration of Acme-dependent services | Registered inside the `withAcmeClient` branch | 04 §3 |
| F-03 Old outcome union | 05 deletes `SubmissionOutcome`/`Unresolved` and updates the port in the same change | 05 §3 |
| F-04 Contract names | Existing names kept | 02 §3 |
| F-05 Audit column constraints | Request body nullable; non-JSON stored as JSON string; audit failures never change outcomes | 02 §9, AC 02-11 |
| F-06 Previous secret variables | Added to the spec 03 checklist and data section | 03 §6 |
| T-02 Repeated `429` not reachable | Trigger `4291` returns `429` four times | 07 §4, AC 04-06 |
| T-03 Charges not observable | `GET /_stub/transactions/{id}` | 07 §5, AC 04-07 |
| T-04 Rate test proves little | Sliding-window assertion at a fake handler; `NotSent` for overflow | 02 AC-10 |
| T-05 Projection equality | `AttentionReasons` is a sorted, joined string | 05 §6 |
| T-06 Out-of-order demo impossible | Hang-and-no-Advice trigger; refund while `Unknown` | 03 AC-06, 07 §4 |
| T-07 RRN unknown to the app | `reference` exposed (Q-09) | 01 §4, 07 §5 |
| G-07 `Failed` after a possible send | `Unknown` when an earlier attempt might have reached Acme | 04 §4.3 |
| G-08 Invalid amounts | `Anomaly` for invalid adjustments; authorised capped at requested | 03 §5.2, 05 §6.4, AC 03-18, 05-14 |
| G-09 `NextReconcileAt` not set on every path | Set by the updater whenever status becomes `Unknown` | 05 §7 |
| G-10 Undefined event keys | Key table and `EventKeys` builder | 05 §5 |
| G-11 Over-broad `Declined` mapping | Ordered mapping; unrecognised is `Unknown` | 02 §7, AC 02-04 |
| G-12 Overlapping notification rows | Ordered tables; unmatched is `Anomaly` | 03 §5.2 |
| G-13 Resending settled payments | Settled status → row processed | 04 §4.3 step 2, AC 04-12 |
| G-14 Endless retries, stuck `Submitted` | Attempt cap; reconciler also sweeps old `Submitted` | 04 §4.3 step 4, §5.2, AC 04-13 |
| G-15 Per-process rate limit | One Worker; per-instance share documented (Q-06) | 02 §8, ADR-005 |
| G-16 Over-long upstream values | Truncation; long keys hashed | 02 §7, 03 §4.1, 05 §5 |
| G-17 Lost notifications during an outage | Recorded as a known limitation with a recovery path | 03 §5.5 |

## Minor

| Finding | Resolution | Fixed in |
|---|---|---|
| V-02 IDs that cannot have an AC | "Verified by" added to their rows | 00 §1–§6 |
| C-06 Duration unit | Seconds | 02 §10 |
| C-07 Exceptions folder | `Application/Common` | 01 §3 |
| C-08 "Credentials" | "Previous password" | 03 §4.1 |
| C-09 23 h vs 24 h | Expiry < 23 h validated at startup; explained | 04 §4.4 |
| A-04 Moving formatter classes | Not moved | 02 §3 |
| F-07 Shell models differ | Specs state the shells are replaced | 01 §3, §4; 06 §5 |
| F-08 Unused columns | `SubmittedAt` → `LastSentAt`; `ResponseDescription` dropped | 04 §7, 05 §8 |
| F-09 Shell pipeline values | Spec values replace them | 02 §8 |
| T-08 Two possible results | Fixed amounts; one result (`Refunded`) | 03 AC-06 |
| T-09 Vague observables | Final status plus one stub charge; one trace ID | 04 AC-10, AC-11 |
| T-10 Problem type | Full URIs in `ProblemTypes` | 01 §4 |
| T-11 SQL file not run by `psql` | `psql` run inside the Testcontainers instance | 06 AC-08 |
| G-18 Hash separator | JSON-array hash | 01 §5.1 |
| G-19 Shared attempt counter | 24 h from `ReceivedAt`; failures counted separately | 03 §5.3, §5.4 |
| G-20 Non-UTF-8 bodies | Parked with Base64 body | 03 §4.1, AC 03-11 |
| G-21 Misconfigured query URL | Alarm on `reconciler.not_received` | 04 §5.3 |
| G-22 Summary edge cases | Unresolved-only groups returned; attention counted once per payment | 06 §3, AC 06-07, 06-12 |

## Questions

| Question | Decision | Log |
|---|---|---|
| Q-01 to Q-10 | All as the reviewer suggested; .NET 11 confirmed by Author | D-17 to D-26 |

## New work arising

- Spec 07 (stub scenarios and seed data) and spec 08 (demo script).
- The stub's amount triggers changed to four-digit endings (D-27): the brief's example amount 1999 would have hit the old `999` hang trigger. Neither the specs nor the review had caught this; it surfaced while fixing T-01.
