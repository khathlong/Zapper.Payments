# Commit notes

Suggested commit messages, one per task, so the work can be committed in logical steps.

- `docs: expand agent instructions and add the spec status workflow`
- `docs: add requirements and feature specs 01-06, and record their resolved decisions`
- `docs: stop unsafe NotSent outcomes, set a 90 s outbox lease and cover reused RRNs in specs 02 and 04`
- `docs: end an RRN collision as Failed, or Unknown if it may have reached Acme, in spec 04`
- `docs: apply the spec review fixes, add specs 07-08 and ADRs 001-005`
- `docs: apply the spec recheck fixes and renumber the duplicated decision log entries`
- `docs: bring the three agent skills in line with AGENTS.md, the ADRs and the specs`
- `docs: separate stub tokens from amount triggers and tighten the three agent skills`
- `feat(payments): derive payment status from payment events and write payments through one retried unit (spec 05)`
- `feat(payments): accept and query payments idempotently without calling Acme (spec 01)`
- `feat(stub): add deterministic Acme scenarios, demo controls and seeded historic payments (spec 07)`
- `feat(acme): add the Acme client with outcome mapping, shared resilience pipeline and audit records (spec 02)`
- `feat(worker): send outbox payments to Acme without charging late and settle unknown outcomes by query (spec 04)`
- `feat(webhooks): authenticate and store Acme notifications, then apply them to payments from the Worker (spec 03)`
- `feat(reports): add the daily settlement summary as one SQL source for the API and psql (spec 06)`
- `test(demo): run every required scenario end to end with demo.sh (spec 08)`
- `docs: complete README.md and SOLUTION.md with design, data model, AWS operability and AI workflow`
- `refactor(application): split feature folders by kind (interfaces, models, enums, exceptions, constants)`
- `refactor(application): rename IdempotencyConflictException to DuplicatePaymentConflictException`
- `refactor(infrastructure): separate interfaces, records and exceptions from classes in each feature folder`
- `refactor: lay out every project by kind, name services and helpers, and add service interfaces and constants`
- `build(compose): name containers payments.*, use payments.database as the DB host and set a simple local password`
- `build(compose): read all secrets from .env instead of defaults in docker-compose.yml`
- `fix(compose): publish the database on host port 5433 to avoid a local PostgreSQL on 5432`
- `chore(git): ignore local launchSettings.json used for debugging`
- `docs: describe how to debug all applications locally beside the containers`
- `docs(ai): add the redacted Acme client build session and close spec 02 (REQ-38)`
