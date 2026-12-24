# Specification final check, 2026-12-21

Checked: `ai/reviews/2026-12-21-spec-recheck.md` and its response, specs 00 to 08, ADR-001 to ADR-005, `AGENTS.md`, `ai/decision-log.md`, `ai/commit-notes.md`, and the code and compose files where a fix depends on them.

This was a reading check. Nothing was built or run, and no existing file was edited.

Severity, as in the recheck: **blocker** = implementing the spec as written would give a wrong money outcome, break the build or a test, or contradict an invariant; **should fix** = a real defect or ambiguity to settle before approval; **minor** = tidy-up.

## Summary

- **22 of 23 findings are resolved. N-20 is not** (minor).
- **No new blockers.**
- **New issues:** 4 should fix (FC-01 to FC-04), 6 minor (FC-05 to FC-10).
- **Ready:** 00, 01, 02, 03, 05, 06, 08. **Not ready:** 04, 07.

---

## 1. Findings from the recheck

"Resolved" means the fix is present in every section named under "Fixed in". Where the fix brought a new issue with it, the note points to section 2.

| Finding | Result | Note |
|---|---|---|
| N-01 Partial authorisation settled at the full amount | Resolved | 05 §6.4, §6.5, §7; 04 §5.2, AC-15; 06 §2, §3, AC-14; 01 §4; 07 §4, AC-09; 08 scenario 9; DEC-15. No fallback to the Advice amount remains. See FC-01 to FC-04. |
| N-02 Column used before it exists | Resolved | 05 §8 adds `NextReconcileAt`; 04 §7 adds only the index and its own columns. |
| N-03 Connection never opens | Resolved | 02 §7, AC-13; 04 AC-04; 07 §4. See FC-07. |
| N-04 `NotSent` after a possible send | Resolved | 02 §7, AC-14; 04 AC-16; DEC-18. Agrees with 04 §4.3 and `AGENTS.md` §4. See FC-08. |
| N-05 Migrator cannot reach internal types | Resolved | 07 §2, §6; 05 §3. See FC-03. |
| N-06 Retries ignore expiry | Resolved | 02 §7, AC-15. After only `429`s the result is `Unknown` rather than `NotSent`, which errs on the safe side. |
| N-07 Stuck-`Submitted` sweep ignores backoff | Resolved | 04 §5.2. |
| N-08 Leftover table in 00 | Resolved | Deleted. |
| N-09 Demo polling and timeouts | Resolved | 08 §2, §3. |
| N-10 Two sets of seeded customers | Resolved | 07 §6. |
| N-11 Limiter capacity and order | Resolved | 02 §8. |
| N-12 Unsaved events and duplicate keys | Resolved | 05 §7, AC-15. The unique index on `(payment_id, source_event_key)` already exists. |
| N-13 Stub tests | Resolved | 07 §2, §7, §8. See FC-09. |
| N-14 Lease against expiry | Resolved | 04 §4.4. The short test lease works because the lease is a parameter of `DispatchBatchAsync`, and validation is at Worker startup. |
| N-15 Duplicate decision numbers | Resolved | D-01 to D-40 are unique. See FC-10. |
| N-16 DEC-15 to DEC-17 without AC | Resolved | Each has a tagged AC and appears in the "Covers" lines. |
| N-17 Missing `ResponseCode` parked too early | Resolved | 03 §4.1, AC-11; mapping rule 3 in §5.2 can now run. |
| N-18 Add and rename `NotFoundAttempts` | Resolved | 03 §6. |
| N-19 Reconciler claim outside `ConcurrencyRetry` | Resolved | 04 §5.2. See FC-05. |
| **N-20 Rows that throw before sending** | **Not resolved** (minor) | The `ClaimCount` cap is checked at 04 §4.3 step 4, after steps 1 to 3. A row that throws while loading (step 1) on every claim never reaches step 4 and is retried without limit, which is the case the finding named ("steps 1 to 4"). AC-17 cannot pass for such a row. *Fix:* check `ClaimCount` before step 1, and let the cap close the row even when the payment cannot be loaded. |
| N-21 Stub memory and unknown IDs | Resolved | 04 AC-04; 07 §5; 08 §2, scenario 10. |
| N-22 Redelivery and rate limit in the stub | Resolved | 07 §4, §5. |
| N-23 "Rejected or ignored" | Resolved | 01 §4, AC-11: ignored. |

---

## 2. New issues

### Should fix

**FC-01. The reconciler's `NotFound` rule is applied to approved payments.** (04 §5.2, §5.3; 05 §6.2)
The third selection condition now sends approved payments without an authorised amount to the query. §5.3 was written for unresolved payments: on `404`, more than 2 minutes after the last send, it appends `Failed` (`not-received`) and increments `reconciler.not_received`. For an approved payment the status stays `Approved`, but it gains a false `approved-after-failed` flag, sets off the alarm meant for a wrong URL or merchant ID (G-21), and remains unconfirmed. A `404` is plausible once Acme's 24-hour window has passed.
*Fix:* for a payment that is already approved, `NotFound` only schedules the next query. Say also that such a payment can stay unconfirmed indefinitely (for example when the query answers `Declined`), and that it is then settled by hand.

**FC-02. 07 AC-09 cannot happen.** (07 §4, AC-09)
The amount triggers use the last four digits, and AC-09 asks for "a `7779` + `tok_partial_auth` payment of 2000". 2000 does not end in `7779`, so nothing is held.
*Fix:* use 27779: the Advice carries 27779 and the query returns `AuthAmount` 13889, as in 08 scenario 9.

**FC-03. Seeding needs two things spec 07 does not state.** (07 §2, §6; `AGENTS.md` §5)
(a) Under DEC-15, an approval counts only if a `SyncResponse` or `Reconciler` event carries `AuthorisedAmount`. The historic payments table gives "Approved 1999" with no source and, except for `seed-006`, no authorised amount. Seeded that way, `seed-001`, `003`, `004` and `005` would be unconfirmed: counted as unresolved in the summary, queried by the reconciler (where the stub has never seen them; see FC-01), and `seed-003` and `seed-004` would stay `Approved`, failing AC-07.
*Fix:* state that every seeded approval is a `SyncResponse` event with `AuthorisedAmount` set.
(b) The Migrator now uses `IHistoricPaymentSeeder` and the seed records from Application, but the table in `AGENTS.md` §5 lets the Migrator reference `Infrastructure` only. It would compile through the transitive reference, and no architecture test covers it.
*Fix:* add `Application` to the Migrator row, with your approval.

**FC-04. 04 AC-15 needs spec 03, which is built later.** (04 AC-15; 00 implementation order)
AC-15 says the Advice makes the payment `Approved`. The Advice endpoint and inbox processor arrive in spec 03, after spec 04, so spec 04 could not meet its definition of done.
*Fix:* in the spec 04 test, append the Advice event through the updater, and move the end-to-end case to spec 03.

### Minor

- **FC-05.** 04 §5.3 puts `ReconcileAttempts++` before the query and outside the "one unit" that follows. `ChangeTracker.Clear()` would discard it. Say which unit writes it.
- **FC-06.** The test lists do not cover the new ACs: 04 §10 says integration AC-01 to AC-14 (not AC-15 to AC-17); 02 §12 says pipeline AC-07 to AC-10 (not AC-13 to AC-15). 04 AC-16 also has no way to be run: no stub trigger returns `503` then `429`, and a mocked `IAcmeClient` cannot see inside a call. It needs a fake handler behind the real client.
- **FC-07.** 02 §7 lists "connect timeout" as `NotSent`, but §8 sets no `ConnectTimeout`, so a slow connect would surface as the attempt timeout and map to `Unknown`. Set one below the attempt timeout. Also, 02 AC-14 speaks of a refused connection "on every attempt", but §8 does not retry connection failures, so there is only one.
- **FC-08.** 02 AC-15 is tagged DEC-04, but DEC-04 is not in that spec's "Covers" line, and 00 lists it under 04 only.
- **FC-09.** Adding the `Acme.Stub` reference to `IntegrationTests` may make `Program` ambiguous for the Api's `WebApplicationFactory` tests (spec 01), since both web projects have a top-level `Program`. Not verified by a build. If so, use a public Api type as the factory's type argument.
- **FC-10.** In the decision log, D-32 ("D-13 and D-14 are not restored") is now superseded by D-34 and D-37 but not marked so, and D-37 does not say that it restores D-14. The pipeline order in 02 §8 also replaces the order recorded on 2026-12-20 without a new entry.

---

## 3. Verdicts

| Spec | Verdict | What remains |
|---|---|---|
| 00 Requirements | **Ready** | Nothing. |
| 01 Payment submission | **Ready** | Nothing blocking; see FC-09. |
| 02 Acme client | **Ready** | Minor: FC-06, FC-07, FC-08. |
| 03 Webhooks and inbox | **Ready** | Nothing. It gains a test if FC-04 is fixed that way. |
| 04 Outbox and reconciler | **Not ready** | FC-01, FC-04. Also N-20, FC-05, FC-06. |
| 05 State machine | **Ready** | Nothing. |
| 06 Daily summary | **Ready** | Nothing. Its seeded figures depend on FC-03 (a). |
| 07 Stub and seed data | **Not ready** | FC-02, FC-03. |
| 08 Demo script | **Ready** | Nothing. Scenario 11 depends on FC-03 (a). |

Spec 05 is first in the implementation order and can be approved now, as can 01. Spec 07 is third, so FC-02 and FC-03 are the next to settle.
