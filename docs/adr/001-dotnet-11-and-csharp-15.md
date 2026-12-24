# ADR-001 — .NET 11 and C# 15

| | |
|---|---|
| **Status** | Accepted |
| **Date** | 2026-12-21 |

## Context

The brief asks for C# on .NET 8. .NET 8 and .NET 9 reached end of support on 10 November 2026, the day .NET 11 was released. A new payments service starting on an unsupported runtime would need an upgrade before it ever reached production. C# 15, which ships with .NET 11, adds union types with exhaustive `switch` checking, which suit payment outcomes well.

## Decision

Use **.NET 11 and C# 15**. Zapper (Jason, via OfferZen) confirmed on 21 December 2026 that this is acceptable.

The target framework and language version live only in `Directory.Build.props`, with the SDK pinned in `global.json`. Union types are confined to `Domain/Outcomes`, one case per file.

## Consequences

- The service starts on a supported runtime with no upgrade debt.
- The compiler forces every `GatewayOutcome` case to be handled wherever outcomes are switched on, which removes a class of "forgot a case" bugs in the dispatch and reconciler code.
- .NET 11 is a Standard Term Support release (two years). An upgrade to the next LTS release would be planned within that window.
- Falling back to .NET 8 would mean changing two properties and rewriting the outcome union as records with an abstract base: one folder.

## Alternatives considered

- **.NET 8 as written:** follows the brief literally, but builds on an out-of-support runtime.
- **.NET 10 (LTS):** supported for longer, but without union types; a reasonable choice for a team that prefers LTS only.
