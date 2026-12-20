# Decision log

## 2026-12-20: project setup

### Deviations from the setup instructions
| Item | What was done | Why |
|---|---|---|
| Stop hook | Two `dotnet test` commands instead of one | `dotnet test` accepts only one project argument. |
| Security shells | `BasicAuthVerifier` and `HmacSignatureVerifier` are implemented and tested | The fixed-time and rotation rules only mean something with real code, and the appendix gives a worked example. |
| Extra files | `.gitattributes`; `src/Zapper.Payments.Migrator/MigratorRun.cs` | Keep `demo.sh` LF on Windows; keep `Program.cs` readable. |
| Console logs | Only the trace id is attached; ASP.NET Core and EF SQL categories default to `Warning` | Readability. Override with `Logging__LogLevel__<category>`. |
| Jaeger | Pinned to `2.23.0` | Current 2.x tag at setup time. |

### Choices where the instructions were silent
- Seeded stub tokens: `tok_approve`, `tok_decline_51`, `tok_duplicate_advice`, `tok_out_of_order`.
- Acme pipeline order, outermost first: concurrency limit, retry, circuit breaker, rate limit, attempt timeout, so every
  attempt spends rate budget. The bucket holds one token to avoid bursts above the account limit.
- The stub sends no Advice for the hang scenario, so the reconciler path can be demonstrated.

### Open points for later specs
- **.NET version:** the brief says .NET 8; `net11.0` is pending confirmation.
- **Accent transliteration:** with `InvariantGlobalization`, `string.Normalize` returns the input unchanged (verified on
  SDK 11.0.101). The CardAcceptorName formatter must map accented characters itself.
- **Outbox lease:** three slow 5xx attempts can outlast the 60 s lease. The outbox spec must renew the lease or cap the
  total time.
- **Health timing:** with Postgres stopped, the API probe fails at once and the worker probe after about 30 s, but compose
  marks both unhealthy only after about 80 s (6 retries). Lower `retries` to 3 if under a minute is required.
