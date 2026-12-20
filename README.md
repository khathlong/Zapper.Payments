# Zapper Payments

Payments integration between the Zapper app and Acme Pay (a fictional gateway, simulated by a stub).

**Status:** project skeleton. Payment submission, webhooks, outbox relay, reconciler and daily summary are not built yet.

## Run
Docker is the only run path.

```bash
docker compose up --build        # or ./demo.sh
```

| What | Where |
|---|---|
| API reference | http://localhost:5080/scalar |
| Readiness | http://localhost:5080/health/ready |
| Acme stub ([triggers](src/Acme.Stub/README.md)) | http://localhost:5090 |
| PostgreSQL | localhost:5432 (`payments` / `payments_local`) |

No setup is needed: compose has local test defaults. To override them, copy `.env.example` to `.env`.

### Traces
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
