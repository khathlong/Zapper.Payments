---
name: implement-spec-item
description: Test-first loop for building from ai/specs/. Use when asked to pick up, implement, build, continue or finish a spec, a spec checklist item or an acceptance criterion, or a feature named by its REQ/ACME/DEC ID. Not for writing, reviewing or editing specs, ADRs or docs.
---

# Implement a spec item

`AGENTS.md` holds the rules; this is the loop. One item at a time, nothing unrequested.

## 1. Pick up
- Read the spec, the IDs it covers in `ai/specs/00-requirements.md`, and the ADRs and specs it depends on.
- **Only code a spec whose status is `Approved` or `In progress`.** `Draft` → stop and say so; only the user approves.
- Implementation order: 05, 01, 07, 02, 04, 03, 06, 08. Check that what the item depends on exists in the code.
- On starting an `Approved` spec, set its status to `In progress`.

## 2. Stop and ask
Stop, quote both sides and ask if the item is missing or ambiguous; if the spec contradicts `AGENTS.md`, an ADR,
another spec or the brief; or if an acceptance criterion cannot pass as written. Never settle it silently in code.
Also ask before adding a package, changing the schema outside the item, changing a public API contract, restructuring
or relaxing a rule in `AGENTS.md`.

## 3. Failing tests first
- At least one NUnit test per acceptance criterion, named `Method_Scenario_ExpectedResult`.
- Tag it with each `REQ`, `ACME` or `DEC` ID in the criterion's `Req` column: `[Property("Req", "REQ-07")]`.
  Review finding IDs (`G-`, `N-`, `F-`, `T-`, `Q-`, `C-`) are not requirements.
- **Run them and see them fail** for the expected reason.
- Anything touching the database: Testcontainers, in `IntegrationTests` (see `persistence-conventions`). Moq only for
  non-database ports such as `IAcmeClientService`. Time: `FakeTimeProvider`. State machine: FsCheck properties.

## 4. Implement
The smallest change that passes, each type in its own file in the project that owns it (`AGENTS.md` §5 and §6).

## 5. Verify
```bash
dotnet build      # zero warnings
dotnet test       # unit, integration (Docker needed) and architecture tests
```
Never weaken a test to make code pass. If Docker is unavailable, say which tests did not run.
`docker compose up --build --wait` must still bring every service up healthy.
A new setting goes in the options class, `.env.example`, `docker-compose.yml` and the `SOLUTION.md` table.
No card token, email or secret in logs or committed files.

## 6. Record
- Tick the item in the spec's checklist; set `Done` only when the definition of done (`AGENTS.md` §12) is met.
- Put decisions and deviations in `ai/decision-log.md` (next `D-` number). Any other spec change is proposed and
  approved first.
- Add a one-line commit message to `ai/commit-notes.md` and give it in the reply.
- **Never commit, push or rewrite history.** `git add` only when asked.
