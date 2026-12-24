# 08 — Demo script

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-17 to REQ-24 (demonstrated end to end), REQ-30, REQ-33, DEC-04, DEC-15 |
| **Depends on** | 01 to 07 |
| **Implementation order** | 8th (last) |
| **Last updated** | 2026-12-21 (new after spec review; revised after recheck) |

## 1. Purpose

One command that proves the system works, for reviewers and for the video. `./demo.sh` runs every scenario the brief asks us to demonstrate against the running containers and prints a pass/fail table. README.md and SOLUTION.md are written after this spec, as the final documentation step.

## 2. Requirements for the script

- Bash, `curl` and `jq` only (README lists them as prerequisites).
- Starts with `docker compose up --build --wait`. If `--wait` fails only because the migrator exited, falls back to polling `GET /health/ready` and the stub's `/health` until healthy (timeout 120 s).
- Each scenario uses a fresh `appPaymentId` (`demo-<scenario>-<timestamp>`), so the script can be re-run.
- Polls every second until **the scenario's expected state** is reached (status **and** any expected amounts or counts), or a per-scenario timeout passes. Polling until "not `Processing`" is not enough: after a reversal or refund the payment is already `Approved` (N-09). Timeouts: 90 s by default; **150 s** for every scenario that involves a hang (5b, 8, 9).
- Prints one line per scenario and a summary; exits `0` only if every scenario passes.
- Uses the stub's demo-control endpoints from spec 07; reads `reference` from our API to target reversals and refunds.
- Scenarios that check the effect of an Advice (4, 9) wait until the stub reports the expected `adviceDeliveries` **and** the database shows the inbox row processed, before asserting (N-09). Evidence comes from read-only `docker compose exec -T postgres psql …` queries.
- Scenario 10 proves "nothing was sent" from **our** `acme_interactions` table (no row with an HTTP status for that payment), because the stub forgets its records when restarted (N-21).
- Ends by printing the daily summary for **20 December 2026** (seed data) and for today.

## 3. Scenarios

| # | Requirement | Steps | Expected |
|---|---|---|---|
| 1 | REQ-17 Approved | Submit `cust-approve`, 1999 | `Approved`, authorised 1999 |
| 2 | REQ-18 Declined | Submit `cust-decline`, 1999 | `Declined`, message "There was not enough money in the account.", `retryable` false |
| 3 | REQ-19 Same payment twice | Submit `cust-approve` twice with one `appPaymentId`; then again with a different amount | `202`, then `200` with the same `reference`; then `409` |
| 4 | REQ-20 Duplicate notifications | Submit `cust-duplicate-advice` | `Approved`; the stub reports 3 Advice deliveries; the database shows 1 inbox row and 1 Advice event |
| 5 | REQ-21 Out of order | (a) Submit `cust-advice-first`: Advice arrives before the response. (b) Submit `cust-approve` with amount 17777 (hang, no Advice); while `Processing`, refund 17777 via the stub | (a) `Approved`. (b) Stays `Processing`, then `Refunded` once the reconciler resolves the approval |
| 6 | REQ-22 Reversal | Submit `cust-approve`, 2500; when `Approved`, reverse 2500 via the stub | `Reversed` |
| 7 | REQ-23 Refund | Submit `cust-approve`, 5000; when `Approved`, refund 1500 via the stub | `PartiallyRefunded`, refunded 1500 |
| 8 | REQ-24 Timeout | Submit `cust-approve`, amount 27777 | `Processing` after the 35 s timeout; then `Approved` via the reconciler; stub shows **1** submission |
| 9 | Bonus: partial authorisation, synchronous response lost | Submit `cust-partial`, amount 27779 | First `Approved` with `authorisedAmount` null (only the Advice arrived), then `authorisedAmount` 13889 after the reconciler's query (DEC-15) |
| 10 | Bonus: never charge late | `docker compose stop acme-stub`; submit `cust-approve`, 1999; wait 70 s; `docker compose start acme-stub` | `Failed`; no `acme_interactions` row with an HTTP status for the payment (DEC-04) |
| 11 | REQ-30 Daily summary | `GET /reports/daily-summary?date=2026-12-20` | Lines for the three seeded sub-merchants matching spec 07 §6 |

Output format:

```
#   Scenario                         Requirement  Expected            Actual              Result
1   Approved                         REQ-17       Approved            Approved            PASS
…
Summary: 11 passed, 0 failed
```

## 4. Acceptance criteria

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | On a clean checkout with Docker, `./demo.sh` brings the system up and all scenarios pass. | REQ-33 |
| AC-02 | Running `./demo.sh` twice in a row passes both times. | REQ-17–24 |
| AC-03 | A failing scenario prints `FAIL` with the actual status and makes the script exit non-zero. | REQ-08 |
| AC-04 | The script finishes in under 6 minutes. | — |

## 5. Implementation checklist

- [x] `demo.sh` (executable), scenarios 1–11
- [x] Prerequisites and usage noted for README.md
- [x] Run twice; record the output in `ai/reviews/` as evidence
- [x] Suggested commit message in `ai/commit-notes.md`
