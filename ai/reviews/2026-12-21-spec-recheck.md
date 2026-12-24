# Specification recheck, 2026-12-21

Checked: `ai/reviews/2026-12-21-spec-review.md` and its response, specs 00 to 08, ADR-001 to ADR-005, `AGENTS.md`, `ai/decision-log.md`, and the code, Docker files and skills where a spec depends on them.

This was a reading check. Nothing was built or run.

Severity: **blocker** = implementing the spec as written would give a wrong money outcome, break the build or a test, or contradict an invariant; **should fix** = a real defect or ambiguity to settle before approval; **minor** = tidy-up.

## Summary

- **57 of 58 findings are resolved. G-01 is not.** Some resolved findings leave a related gap, listed in section 2 as "N-xx".
- **Five new blockers:** N-01 to N-05.
- **Ready:** 00, 01, 03, 06. **Not ready:** 02, 04, 05, 07, 08.

---

## 1. Findings from the review

### Coverage and contradictions

| Finding | Result | Note |
|---|---|---|
| V-01 Behaviour IDs without AC | Resolved | All ten listed IDs now have an AC. The new DEC-15 to DEC-17 do not (N-16). |
| V-02 IDs that cannot have an AC | Resolved | The text speaks of a "Verified by column"; it is inline text in "Covered by". |
| V-03 ADRs missing | Resolved | ADR-001 to ADR-005 exist. |
| C-01 `IAcmeClient` location | Resolved | 02 §3, 05 §3. The signature also changes (parameter order, query takes `Payment`), which 05 §3 does not mention. |
| C-02 Duplicate verifiers | Resolved | 03 §3. |
| C-03 `WorkerOptions` location | Resolved | 04 §3. |
| C-04 Worker class names | Resolved | 03 §3, 04 §3. |
| C-05 `Retry-After` cap | Resolved | 02 §7, §8, AC-07. |
| C-06 Duration unit | Resolved | 02 §10. |
| C-07 Exceptions folder | Resolved | 01 §3. |
| C-08 "Credentials" | Resolved | 03 §4.1. |
| C-09 23 h against 24 h | Resolved | 04 §4.4; `AGENTS.md` no longer carries the 24-hour rule. |

### Architecture and fit with the code

| Finding | Result | Note |
|---|---|---|
| A-01 Contracts outside `Infrastructure.Acme` | Resolved | 03 §3. |
| A-02 Dedupe key in the Api | Resolved | 03 §3, §4.1. |
| A-03 Registration of Acme-dependent services | Resolved | 04 §3. |
| A-04 Moving formatter classes | Resolved | 02 §3 keeps names and location. |
| F-01 Transliteration | Resolved | 02 §6. The four golden strings have the correct field widths. |
| F-02 Docker build and embedded SQL | Resolved | 06 §4, AC-13. The relative path resolves under `WORKDIR /src`. |
| F-03 Old outcome union | Resolved | 05 §3. |
| F-04 Contract names | Resolved | 02 §3. Several "missing" records already exist in `Acme/Contracts`. |
| F-05 Audit column constraints | Resolved | 02 §9, AC-11. |
| F-06 Previous secret variables | Resolved | 03 §6 and §11. |
| F-07 Shell models differ | Resolved | 01 §3, §4; 06 §5. |
| F-08 Unused columns | Resolved | 04 §7, 05 §8. |
| F-09 Shell pipeline values | Resolved | 02 §8. See N-11 for values it does not state. |

### Testability

| Finding | Result | Note |
|---|---|---|
| T-01 Hang equals timeout | Resolved | 07 §3 (45 s against 35 s), 04 §9 (5 s against 2 s). |
| T-02 Repeated `429` | Resolved | 07 §4 trigger `4291`, 04 AC-06. Three pipeline attempts, then `NotSent`. |
| T-03 Charges not observable | Resolved | 07 §5, 04 AC-07. |
| T-04 Rate test | Resolved | 02 AC-10. See N-11. |
| T-05 Projection equality | Resolved | 05 §6. |
| T-06 Out-of-order demonstration | Resolved | 03 AC-06, 07 §4. |
| T-07 RRN unknown to the app | Resolved | 01 §4, 07 §5. |
| T-08 Two possible results | Resolved | 03 AC-06. |
| T-09 Vague observables | Resolved | 04 AC-10, AC-11. |
| T-10 Problem type URIs | Resolved | 01 §4. |
| T-11 SQL under `psql` | Resolved | 06 AC-08. |

### Gaps and risks

| Finding | Result | Note |
|---|---|---|
| G-01 Advice overwrites partial authorisation | **Not resolved** | Fixed only when a synchronous or query result exists. 05 §6.4 rule 2 still falls back to the requested amount, and nothing later corrects it (N-01). |
| G-02 Advice erases cardholder message | Resolved | 05 §6.3, AC-13; 03 AC-15. |
| G-03 Charge after expiry | Resolved | 04 §4.3 step 3, AC-05. Related gaps: N-04, N-06. |
| G-04 Missing columns | Resolved | 04 §7. See N-02 for the order of migrations. |
| G-05 Shared transaction and retry | Resolved | 05 §7, AC-15. See N-12. |
| G-06 Unapplied adjustments | Resolved | 06 §3, AC-11. |
| G-07 `Failed` after a possible send | Resolved | Fixed across calls, which was the finding. The within-call case is N-04. |
| G-08 Invalid amounts | Resolved | 03 §5.2, 05 §6.4, §6.5. |
| G-09 `NextReconcileAt` not always set | Resolved | 05 §7. See N-02. |
| G-10 Undefined event keys | Resolved | 05 §5; keys in 03 and 04 agree with the table. |
| G-11 Over-broad `Declined` | Resolved | 02 §7. |
| G-12 Overlapping rows | Resolved | 03 §5.2. See N-17. |
| G-13 Resending settled payments | Resolved | 04 §4.3 step 2, AC-12. |
| G-14 Endless retries, stuck `Submitted` | Resolved | 04 §4.3 step 4, §5.2. See N-07. |
| G-15 Per-process rate limit | Resolved | 02 §8, ADR-005, `AGENTS.md` §4. |
| G-16 Over-long values | Resolved | 02 §7, 03 §4.1, 05 §5. |
| G-17 Lost notifications | Resolved | 03 §5.5. |
| G-18 Hash separator | Resolved | 01 §5.1. |
| G-19 Shared attempt counter | Resolved | 03 §5.3, §5.4. See N-18. |
| G-20 Non-UTF-8 bodies | Resolved | 03 §4.1, AC-11. |
| G-21 Misconfigured query URL | Resolved | 04 §5.3. |
| G-22 Summary edge cases | Resolved | 06 §3, AC-07, AC-12. |

### `AGENTS.md` and the decision log

- `AGENTS.md` contains the changes the response implies: no submission after `ExpiresAt`, the Advice amount as the requested amount, one Worker with a per-instance rate share, and the `ConcurrencyRetry` unit of work.
- `ai/decision-log.md` records Q-01 to Q-10 (D-15 to D-24) and the further changes (D-25 to D-29). See N-15 for the duplicated numbers.

---

## 2. New contradictions and gaps

### Blockers

**N-01. A partial authorisation can still settle at the full amount.** (05 §6.4, 04 §4.3 step 2, §5.2; `AGENTS.md` §4; ADR-003)
If the synchronous response is lost (timeout or crash) and the Advice arrives before the reconciler's query, the payment becomes `Approved` with `AuthorisedAmount` = requested amount. The reconciler selects only `Unknown` and `Submitted`, so it never queries, and no flag is raised because the Advice amount matches. The daily summary then overstates what the merchant is owed. The fallback also contradicts `AGENTS.md` §4: "The authorised amount comes only from the synchronous response or the transaction query".
*Fix:* leave `AuthorisedAmount` null when only the Advice has arrived, and have the reconciler query approved payments that lack it. Decide what the summary and the app show meanwhile. Add an AC: `tok_partial_auth` with a lost synchronous response.

**N-02. Spec 05 uses a column that spec 04 creates.** (05 §7 step 4, §8; 04 §7)
`PaymentProjectionUpdater` sets `NextReconcileAt`, but the column arrives in `AddDispatchAndReconcileFields`, four specs later. Spec 05 would not compile as written.
*Fix:* move `NextReconcileAt` to `AddStateMachineFields`.

**N-03. A connection that never opens has no outcome.** (02 §7, §8; 04 AC-04; 08 scenario 10)
The mapping covers a timeout, or a connection lost "after the request was written". It has no row for a refused connection or DNS failure, and the retry rule does not cover one either. If it falls to `Unknown`, then with the stub stopped the row is marked processed and the reconciler waits out the 2-minute grace and its backoff. 04 AC-04 expects a payment "never sent" with `Failed`, and demo scenario 10 times out at 90 s.
*Fix:* add a row mapping a failure to connect to `NotSent`, with a unit test. The earlier D-13 said this; D-30 dropped it.

**N-04. `NotSent` can follow an attempt that reached Acme.** (02 §7; 04 §4.3 step 7; `AGENTS.md` §4)
Within one call, a `503` followed by a `429` with `Retry-After` above 5 s, or by an open circuit, maps to `NotSent`. Spec 04 then restores `FirstSentAt` to null, and at expiry records `Failed`: "Nothing was charged", although the first attempt may have charged. The same applies to `Misconfigured` and `Rejected` after a `5xx`.
This is the rule of the earlier D-13, which D-30 records as deliberately not restored. The decision is yours; D-30 gives no rationale and does not state this consequence.
*Fix, if reconsidered:* return `NotSent` only when no attempt in the call could have reached Acme, otherwise `Unknown`.

**N-05. Spec 07 cannot call the write pattern from the Migrator.** (07 §6; 05 §7)
`ConcurrencyRetry` is `internal` in Infrastructure, and there is no `InternalsVisibleTo`. Neither spec makes it or `PaymentProjectionUpdater` public, or says the updater is registered by `AddInfrastructure()`.
*Fix:* offer a public way in, for example a seeding service behind an interface that Infrastructure implements, or state that both types are public and registered.

### Should fix

**N-06. Pipeline retries ignore expiry.** (02 §8; 04 §4.3) Expiry is checked once, before the call. Limiter queueing and two retries can submit after `ExpiresAt`, against "Nothing is submitted to Acme after a payment's `ExpiresAt`". *Fix:* pass the deadline to the client and stop before any attempt that would start after it.

**N-07. The stuck-`Submitted` sweep ignores backoff.** (04 §5.2) The second condition tests only `last_sent_at`. The claim and "schedule next query" set `NextReconcileAt`, which that condition never reads, so such a payment is queried every interval. *Fix:* also require `next_reconcile_at IS NULL OR next_reconcile_at <= @now`.

**N-08. The spec map in 00 has a leftover table.** (00, under "Verified by") Six rows of the old order (05, 01, 02, 04, 03, 06) follow the text and contradict the new eight-spec order. *Fix:* delete them.

**N-09. Demo polling and timeouts.** (08 §2, §3) "Poll until not `Processing`" returns at once in scenarios 6 and 7, where the status is already `Approved`. Scenarios 4 and 9 check Advice effects that may not have been processed yet. Scenario 5b involves a hang but gets 90 s, and the second reconciler query can fall beyond it. *Fix:* poll until the expected state, and give 5b 150 s.

**N-10. Seeded customers.** (07 §6) The existing customers are `CUST-APPROVE`, `CUST-DECLINE`, `CUST-DUPLICATE` and `CUST-OUTOFORDER`; the table uses `cust-approve` and so on. "Existing seeded customers are kept" leaves two sets, and one with the removed `tok_out_of_order`. *Fix:* say the old four are replaced.

**N-11. Limiter capacity and order are unstated.** (02 §8) The shell uses a bucket of one token, inside the retry. The spec replaces the shell's values without giving capacity or order. A bucket of 20 would fail AC-10. *Fix:* state capacity 1 and the pipeline order.

**N-12. The updater must include the unsaved events.** (05 §7) A database query does not return events that are only added to the change tracker. Two writers adding the same event key would also raise a unique violation, which the retry does not catch. *Fix:* say that `Derive` receives stored plus new events, and whether `23505` on the event index is retried.

**N-13. Stub tests in spec 07.** (07 §7, §8) AC-05 and AC-06 refer to "our endpoint", which spec 03 builds later. `IntegrationTests` has no reference to `Acme.Stub`, and its `Program` is not `Acme.Stub.Program`. *Fix:* use a fake receiver in the tests and name the reference and entry-point type to add.

### Minor

- **N-14.** With `OUTBOX_LEASE_SECONDS` at 60 or more and expiry at 60 s, a reclaimed row is always past expiry, so the resend in 04 §4.4 and AC-07 happens only with a shortened test lease. An Advice processed first would also settle the payment before any resend.
- **N-15.** The decision log uses D-13 to D-16 twice. The commit notes still describe the D-13 and D-14 changes that the specs no longer contain.
- **N-16.** DEC-15, DEC-16 and DEC-17 have no AC tagged with their ID and are missing from the "Covers" lines of 01, 03 and 05.
- **N-17.** 03 §4.1 parks an Advice with a missing `ResponseCode` as `unparseable`, so mapping rule 3 in §5.2 can never run.
- **N-18.** 03 §6 says to add `NotFoundAttempts` and also to rename `Attempts` to it.
- **N-19.** The reconciler's claim writes `payments` outside `ConcurrencyRetry` (04 §5.2), against `AGENTS.md` §5.
- **N-20.** `Attempts` rises only at step 5, so a row that throws in steps 1 to 4 is still retried without limit.
- **N-21.** The stub keeps records in memory, so "zero submissions" after a restart (04 AC-04, demo 10) proves nothing unless the check is made differently. The response for an unknown ID on `/_stub/transactions/{id}` is not stated.
- **N-22.** 07 §5 drops `transactionUuid`, so a Transaction Status redelivery cannot be triggered. The "always on" table omits the 20 requests per second limit.
- **N-23.** 01 AC-11 allows "rejected or ignored". Choose one.

---

## 3. Verdicts

| Spec | Verdict | Blocking items |
|---|---|---|
| 00 Requirements | **Ready** | None. Delete the leftover table (N-08). |
| 01 Payment submission | **Ready** | None. It is implemented after 05, which is not ready. |
| 02 Acme client | **Not ready** | N-03, N-04 |
| 03 Webhooks and inbox | **Ready** | None |
| 04 Outbox and reconciler | **Not ready** | N-01 (reconciler selection), N-03, N-04 |
| 05 State machine | **Not ready** | N-01, N-02 |
| 06 Daily summary | **Ready** | None. Its figures are only right once N-01 is fixed in 05 and 04. |
| 07 Stub and seed data | **Not ready** | N-05 |
| 08 Demo script | **Not ready** | N-03 (scenario 10). Fix N-09 at the same time. |

05 is first in the implementation order, so settle N-01 and N-02 first.
