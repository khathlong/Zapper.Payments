---
name: implement-spec-item
description: Implement one item from ai/specs/ test-first. Use when asked to build, implement or finish a spec item or requirement (REQ-xx).
---

# Implement a spec item

1. Read the spec in `ai/specs/` and `ai/specs/00-requirements.md`. If the item is missing or ambiguous, say so and stop.
2. Turn each acceptance criterion into a failing test tagged `[Property("Req", "REQ-xx")]`. Run it and see it fail.
3. Implement the smallest change that passes. Follow the invariants in `AGENTS.md`.
4. Run `dotnet build` (zero warnings) and `dotnet test`.
5. Tick the item in the spec.
6. Record any decision or deviation in `ai/decision-log.md`. Never change a spec silently: propose first.
