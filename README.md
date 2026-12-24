# Zapper Payments

Payments integration between the Zapper app and Acme Pay (a fictional gateway, simulated by a stub). The app submits
a payment; the service sends it to Acme with the customer's stored card, keeps the record correct as approvals,
declines, reversals and refunds arrive, and produces a daily settlement summary per sub-merchant.

Design, data model, assumptions, AWS notes and AI workflow are in [SOLUTION.md](SOLUTION.md).

## Run
Docker with Compose is all that is needed. Ports 5080, 5090 and 5433 must be free.

```bash
cp .env.example .env    # once; holds the local test secrets
docker compose up --build --wait
```

This starts PostgreSQL, runs the migrations and seed data, then starts the API, the Acme stub and the Worker.

| What | Where |
|---|---|
| API reference | http://localhost:5080/scalar |
| Readiness | http://localhost:5080/health/ready |
| Acme stub ([triggers](src/Acme.Stub/README.md)) | http://localhost:5090 |
| PostgreSQL | localhost:5433 (database `payments`, user `payments`, password `postgres`) |

Compose reads the passwords, keys and secrets from `.env` and stops with a message if one is missing. The values
in `.env.example` are for local testing only (see [Configuration](SOLUTION.md#configuration)). `./demo.sh` creates
`.env` from it if there is none.

```bash
docker compose down        # stop
docker compose down -v     # stop and delete the data
```

## Debugging locally

All four applications can run on your machine beside the containers, without touching them. Only PostgreSQL is
shared, and the local applications use their own database, `payments_debug`.

| Application | Local | Container |
|---|---|---|
| API (`/scalar`) | http://localhost:5180 | http://localhost:5080 |
| Acme stub | http://localhost:5190 | http://localhost:5090 |

1. Start the database: `docker compose up -d --wait postgres`.
2. Run `Zapper.Payments.Migrator` once. It creates and seeds `payments_debug`.
3. In Visual Studio, choose **Configure Startup Projects** → **Multiple startup projects** and start `Acme.Stub`,
   `Zapper.Payments.Api` and `Zapper.Payments.Worker`.

The settings are in each project's `Properties/launchSettings.json`, which is not in git because it holds the values
from `.env`. On Windows, the Worker's heartbeat needs the folder `C:\tmp` (on the drive the project is on).

## Demo
`./demo.sh` starts the stack, runs every scenario the brief asks for, prints a pass/fail table and exits non-zero
if any fails. It takes about 4 minutes and needs `bash` (Git Bash on Windows), `curl` and `jq` besides Docker.

## Try it

| Endpoint | Purpose |
|---|---|
| `POST /payments` | Submit a payment: `202`, or `200` for a repeat, `409` if the same ID has a different body |
| `GET /payments/{appPaymentId}` | Current state |
| `GET /reports/daily-summary?date=YYYY-MM-DD` | Settlement summary for one SAST day |
| `POST /webhooks/acme/advice`, `/webhooks/acme/transaction-status` | Called by Acme |

```bash
curl -i -X POST http://localhost:5080/payments \
  -H 'Content-Type: application/json' \
  -d '{"appPaymentId":"try-1","customerId":"cust-approve","subMerchantId":"ZAP0004182","amount":1999}'

curl http://localhost:5080/payments/try-1
curl 'http://localhost:5080/reports/daily-summary?date=2026-12-20'
```

Amounts are in cents. The status is `Processing` until Acme's outcome is known.

The seed has three sub-merchants (`ZAP0004182` to `ZAP0004184`), settled payments on 2026-12-20, and one customer per
stub behaviour: `cust-approve`, `cust-decline`, `cust-do-not-honour`, `cust-retryable`, `cust-duplicate-advice`,
`cust-partial` and `cust-advice-first`.

The summary is also a plain SQL query (run in `bash`):

```bash
docker compose exec -T postgres psql -U payments -d payments -v report_date=2026-12-20 < docs/sql/daily-summary.sql
```

## Traces
```bash
OTEL_EXPORTER_OTLP_ENDPOINT=http://jaeger:4317 docker compose --profile observability up --build
```
Then open http://localhost:16686.

## Develop
Needs the .NET SDK in `global.json`, plus Docker for the integration tests.

```bash
dotnet tool restore
dotnet build
dotnet test
```

| Path | Contents |
|---|---|
| `src/Zapper.Payments.Domain` | Entities, outcomes and the payment state machine |
| `src/Zapper.Payments.Application` | Request and response models, service interfaces |
| `src/Zapper.Payments.Infrastructure` | Database, migrations, Acme client, outbox and inbox |
| `src/Zapper.Payments.Api` | HTTP endpoints and webhook authentication |
| `src/Zapper.Payments.Worker` | Outbox dispatch, inbox processing, reconciler |
| `src/Zapper.Payments.Migrator` | Migrations and seed data |
| `src/Acme.Stub` | The Acme stand-in |
| `tests/` | Unit, integration and architecture tests |
| `ai/`, `.claude/`, `AGENTS.md` | Specs, decision log, reviews, skills and agent instructions |
| `docs/` | ADRs and the daily summary SQL |
