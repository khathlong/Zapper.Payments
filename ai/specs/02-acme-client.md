# 02 — Acme client

| | |
|---|---|
| **Status** | Done |
| **Covers** | REQ-06, REQ-07, REQ-13, REQ-24, REQ-29, REQ-38, ACME-01 to ACME-11, ACME-13, ACME-17, DEC-09, DEC-18 |
| **Depends on** | 00-requirements, 05 (`GatewayOutcome`, updated `IAcmeClientService` port), 07 (stub triggers for integration tests) |
| **Used by** | 04 (dispatch and reconciler) |
| **Implementation order** | 4th |
| **Last updated** | 2026-12-21 (revised after spec review and recheck) |

## 1. Purpose

A typed, resilient client for Acme's payment and transaction-query endpoints. It is the **anti-corruption layer**: the only code that knows Acme's wire format and quirks, translating every Acme result into a `GatewayOutcome`. Nothing outside `Infrastructure/Acme` uses an Acme wire type (enforced by `LayerTests.Only_the_Acme_namespace_uses_Acme_contracts`).

The sessions in which this client is built are exported (redacted) to `ai/sessions/` (REQ-38).

## 2. Scope

**In scope:** wire models, JSON settings, `CardAcceptorName` formatting, request building, response mapping, the resilience pipeline, the rate limit, audit records, telemetry.
**Out of scope:** when to send or resend (04); applying outcomes (05); webhooks (03).

## 3. Placement

| Piece | Project / folder |
|---|---|
| `IAcmeClientService` (**public port**, existing) | `Application/Payments` |
| `AcmeClientService` (implements the port; typed `HttpClient`) | `Infrastructure/Acme` |
| Wire records: **keep existing names** (envelope `AcmePaymentRequest`, body `PaymentRequest`); add missing records (header, card, response envelope, response body, response detail) following the same pattern | `Infrastructure/Acme/Contracts`; the serialiser settings `AcmeJsonHelper` in `Infrastructure/Acme` |
| `AcmePaymentRequestBuilderService`, `AcmeResponseHelper`, `SastClockHelper` | `Infrastructure/Acme` |
| `CardAcceptorName` formatter classes: **keep the existing names and location**; add `AsciiTransliterationHelper` beside them | Existing location in `Infrastructure/Acme` |
| `AcmeInteractionRecorderService`, `AcmeBodyRedactionHelper` | `Infrastructure/Acme/Audit` |
| Registration (inside `withAcmeClient: true` only) | `InfrastructureDependencyInjection` |

### The port

```csharp
public interface IAcmeClientService
{
    Task<GatewayOutcome> SubmitPaymentAsync(Payment payment, StoredCard card, SubMerchant subMerchant, CancellationToken ct);
    Task<GatewayOutcome> QueryTransactionAsync(Payment payment, CancellationToken ct);
}
```

It takes domain entities (Application may reference Domain) and returns domain outcomes, so spec 04 can be unit-tested with Moq. Building the wire request happens inside `AcmeClientService` (Q-04).

## 4. Wire format

- **PascalCase** names (`AcmeJsonHelper`: `PropertyNamingPolicy = null`), **unknown fields ignored**, `null` omitted on write (ACME-05).
- Status-like fields (`TransactionStatus`, `Source`, `Code`) are **strings**, never enums.
- `MessageHeader`: `MessageID` = new `Guid.CreateVersion7()` per request; `MessageDateTime` = now in SAST, `yyyy-MM-ddTHH:mm:ss.fff`; `Channel = "App"` (ACME-02, ACME-04).
- `Authorization: Bearer {ACME_API_KEY}` on every request (ACME-01).

## 5. Building a payment request (`AcmePaymentRequestBuilderService`)

| Acme field | Value |
|---|---|
| `MerchantID` | `ACME_MERCHANT_ID` |
| `TransactionID` | `Payment.TransactionId` (**never regenerated**) |
| `OrderNumber` | `Payment.OrderNumber` |
| `Amount` | `Payment.Amount` |
| `CurrencyCode` | `Payment.CurrencyCode` (always sent) |
| `PaymentService` | `CardNotPresent` |
| `Card.Token` | `StoredCard.Token` |
| `CardOnFileScenario` | `CIT` |
| `SubMerchantID` | `SubMerchant.Id` |
| `MerchantCategoryCode` | `SubMerchant.MerchantCategoryCode` |
| `CardAcceptorName` | formatter (section 6) |
| `Email` | `StoredCard.Email` |

## 6. `CardAcceptorName` (ACME-09)

Exactly 40 characters, upper case, printable ASCII, space-padded, read by position.

| Positions | Content (FNB) |
|---|---|
| 1–23 | `FACILITATOR_NAME` + `*` + trading name, truncated to fit 23, padded |
| 24–36 | City, truncated to 13, padded |
| 37–38 | First two characters of the region code |
| 39–40 | Country code |

### Transliteration (F-01)

`string.Normalize` cannot be used: `InvariantGlobalization` is on, so it returns its input unchanged. `AsciiTransliterationHelper` uses an **explicit character map**, applied after upper-casing:

| From | To | From | To |
|---|---|---|---|
| À Á Â Ã Ä Å Ā Ą | A | Ñ Ń Ň | N |
| Æ | AE | Ò Ó Ô Õ Ö Ø Ō | O |
| Ç Ć Č | C | Œ | OE |
| Ð Ď | D | Ŕ Ř | R |
| È É Ê Ë Ē Ę Ě | E | Ś Š Ş | S |
| Ğ | G | ß (and ẞ) | SS |
| Ì Í Î Ï Ī | I | Ť Ţ | T |
| Ł Ľ | L | Þ | TH |
| Ź Ż Ž | Z | Ù Ú Û Ü Ū Ů | U |
| Ý Ÿ | Y | | |

Then: replace any character outside printable ASCII (0x20–0x7E) with a space, **replace `*` in the trading name with a space** (only the facilitator asterisk may appear), collapse repeated spaces, trim.

### Rules

- The asterisk must sit at position **4, 8 or 13**, so `FACILITATOR_NAME` must be 3, 7 or 12 characters; validated at startup. `ZAP` gives position 4.
- `ACQUIRER` selects the format; only `FNB` exists. An unknown acquirer fails at startup.

### Golden examples (`·` is a space)

| Sub-merchant | Expected |
|---|---|
| Cafe del Sol, Cape Town, WC, ZA | `ZAP*CAFE·DEL·SOL·······CAPE·TOWN····WCZA` |
| Café Señora Rosa, Johannesburg, GP, ZA | `ZAP*CAFE·SENORA·ROSA···JOHANNESBURG·GPZA` |
| The Very Long Trading Name Ltd, Port Elizabeth Central, EC, ZA | `ZAP*THE·VERY·LONG·TRADIPORT·ELIZABETECZA` |
| Straße*Bäckerei, Knysna, WC, ZA | `ZAP*STRASSE·BACKEREI···KNYSNA·······WCZA` |

## 7. Mapping results to `GatewayOutcome` (`AcmeResponseHelper`)

Evaluated top to bottom; the first matching row wins. Anything not recognised is `Unknown`, never `Declined` (G-11).

| HTTP / body | Operation | `GatewayOutcome` |
|---|---|---|
| Payment past its `ExpiresAt` before the first attempt starts (N-06) | submit | `NotSent(0)` |
| Connection never opened: refused, DNS failure, TLS failure or connect timeout, **before any byte of the request was written** (N-03) | both | `NotSent(1 s)` |
| Transport timeout, or connection lost after the request was written | both | `Unknown("timeout")` |
| `200`, body unreadable, or `ResponseDetail.Code` missing or empty | both | `Unknown("unreadable-response")` |
| `200`, `TransactionStatus == "Processing"` | query | `Pending` |
| `200`, `TransactionStatus == "Processing"` | submit | `Unknown("processing")` |
| `200`, `Code == "00"` | both | `Approved` (`AuthorisedAmount = AuthAmount ?? Amount`) |
| `200`, `Code != "00"` and `TransactionStatus` in `Success`, `Failure`, `Complete` | both | `Declined` |
| `200`, any other `TransactionStatus` | both | `Unknown("unrecognised-status")` |
| `404` | query | `NotFound` |
| `409` with `E09` | submit | `ReferenceInUse(body TransactionID)` |
| `429` after the pipeline gives up, or `Retry-After` above 5 s (C-05) | both | `NotSent(Retry-After)` |
| Local rate limiter or bulkhead rejection, circuit open | both | `NotSent(1 s)` |
| `401` or `403` | both | `Misconfigured(code)` |
| `400` | both | `Rejected(code, description)` |
| `500`–`504` after retries, `408`, `404` on submit, any other status | both | `Unknown("http-{status}")` |

### The "could it have reached Acme?" rule (N-04, DEC-18)

A single call can make up to three attempts. `AcmeClientService` records, per call, whether **any** attempt could have reached Acme: an attempt that wrote the request and then got a `5xx`, a `408`, a timeout or a lost connection. If such an attempt happened, the final result can no longer be `NotSent`, `Misconfigured` or `Rejected`; it becomes `Unknown("possible-earlier-attempt")`. Example: `503`, then `429` with `Retry-After: 30` → `Unknown`, not `NotSent`. This restores the earlier decision D-13. The flag is carried in the Polly `ResilienceContext` and read once the pipeline returns.

### Never past the expiry (N-06)

`SubmitPaymentAsync` uses `Payment.ExpiresAt` as a deadline. Before **every** attempt, including retries and after waiting for a rate-limiter token, the client checks `TimeProvider.GetUtcNow()`: past the deadline, it makes no further attempt and returns `NotSent(0)` if no attempt has been made, otherwise `Unknown("expired-during-retry")`. Queries have no deadline.

Descriptive strings are truncated to the column lengths in spec 05 §8 (G-16). `AuthorisedAmount` is passed through as received; spec 05 caps it at the requested amount (G-08).

## 8. Resilience (REQ-06, ACME-10, ACME-11, DEC-09)

One named `HttpClient` serves both endpoints, so they **share** every limit. These values **replace** the shell's current registration (F-09).

**Pipeline order**, outermost first: total timeout → retry → circuit breaker → rate limiter → concurrency limiter → attempt timeout. The rate limiter sits inside the retry, so **every attempt, including each retry, takes a token** (N-11).

| Setting | Value |
|---|---|
| `HttpClient.Timeout` | Infinite (the pipeline owns timeouts) |
| `PooledConnectionIdleTimeout` | 50 s (Acme closes idle connections at 60 s) |
| Rate limiter (N-11) | Token bucket: **token limit 1**, 1 token per replenishment period, replenishment period = 1 s ÷ `ACME_MAX_REQUESTS_PER_SECOND` (50 ms at 20), auto-replenish, queue 50 (oldest first); rejection → `NotSent`. A limit of 1 smooths requests evenly instead of allowing a burst of 20. |
| Concurrency limiter | 40 concurrent, queue 0; rejection → `NotSent` |
| Retry | Max **2** retries, **only** on `429` (wait `Retry-After` when it is 5 s or less; above 5 s, stop and return `NotSent(Retry-After)` so spec 04 reschedules) and `5xx`; exponential backoff with jitter. **Never** on timeouts, other `4xx`, or connection failures after the request was sent. Retries resend the identical body, so the same `TransactionID`. |
| Attempt timeout | `ACME_REQUEST_TIMEOUT_SECONDS` (35 s; above Acme's 30 s worst case) |
| Total timeout | 60 s |
| Circuit breaker | Opens at 50 % failures over ≥ 20 calls in 30 s; breaks 15 s. Counts `5xx` and timeouts only. |

**The rate limit is per process.** `ACME_MAX_REQUESTS_PER_SECOND` is this instance's share of Acme's account-wide 20 rps. This assignment runs **one** Worker with the full 20. Running N Workers means setting it to 20 ÷ N (ADR-005, Q-06).

## 9. Audit (REQ-29, F-05)

Every call writes one `acme_interactions` row in its own short transaction, so the audit survives a failed business transaction.

| Column | Value |
|---|---|
| `PaymentId`, `Direction`, `Operation` | payment; `Outbound`; `SubmitPayment` or `QueryTransaction` |
| `OurMessageId`, `AcmeMessageId` | from the envelopes, when present |
| `HttpStatus`, `DurationMs` | around the whole pipeline |
| `RequestBody` | redacted JSON; **null** for a query (no body) |
| `ResponseBody` | JSON as received; a non-JSON body (e.g. an HTML `502` page) is stored as a JSON string, truncated to 4 KB |
| `Error` | exception type and message for transport failures |

Redaction (`AcmeBodyRedactionHelper`): `Card.Token` → `****` + last 4; `Email` → first character + `***@` + domain. The `Authorization` header is never stored.

**An audit failure never changes the call's outcome**: it is logged at `Error`, counted (`acme.audit_failures`) and swallowed.

## 10. Observability (REQ-07)

- Client spans `acme.submit_payment` / `acme.query_transaction` with tags `acme.transaction_id`, `acme.order_number`, `acme.response_code`, `acme.outcome`.
- Histogram `acme.request.duration` in **seconds** (OpenTelemetry convention, matching `Telemetry.cs`), tags `operation`, `outcome`.
- Counters `acme.responses` (tags `operation`, `http_status`, `code`), `acme.rate_limited` (tag `source`: `acme_429`, `local_limiter`), `acme.audit_failures`.
- Gauge `acme.circuit.state` (0 closed, 1 half-open, 2 open).
- Logs: `Information` per outcome; `Warning` on `NotSent`, `Unknown`, circuit open; `Error` on `Misconfigured`. Never log the token, email or API key.

## 11. Acceptance criteria

| # | Given / When / Then | Req |
|---|---|---|
| AC-01 | The serialised request matches Appendix A field for field: PascalCase envelope, all facilitator fields, `CurrencyCode` present, bearer header set. | ACME-01–03, ACME-09 |
| AC-02 | `MessageDateTime` is SAST without offset, with milliseconds (UTC `11:56:36.533Z` → `13:56:36.533`). | ACME-04 |
| AC-03 | A query response with unknown extra fields and `TransactionStatus: "Processing"` maps to `Pending` without error. | ACME-05, ACME-13 |
| AC-04 | `Success` + `51` maps to `Declined`; a `200` with no `ResponseDetail` maps to `Unknown`. | ACME-06, G-11 |
| AC-05 | `AuthAmount` below `Amount` maps to `Approved` with the smaller `AuthorisedAmount`. | ACME-17 |
| AC-06 | The four golden `CardAcceptorName` examples produce the exact strings; a 4-character facilitator name fails startup validation. | ACME-09, F-01 |
| AC-07 | `429` with `Retry-After: 1`, then `200`: retried once with an identical body, returns the `200` outcome. `429` with `Retry-After: 30`: not retried, returns `NotSent(30 s)`. | ACME-10, C-05 |
| AC-08 | A request that hangs beyond the attempt timeout returns `Unknown("timeout")` and is **not** retried. | REQ-24, ACME-12 |
| AC-09 | `503` on every attempt → `Unknown`; `409 E09` → `ReferenceInUse` with the body's `TransactionID`; `401` → `Misconfigured`; `400` → `Rejected`. | ACME-10 |
| AC-10 | 100 concurrent submissions through the pipeline against a fake handler that answers in 50 ms: no 1-second sliding window sees more than 21 requests start, and every call returns a `GatewayOutcome` (no exceptions); those over the limits return `NotSent`. | REQ-06, DEC-09, T-04 |
| AC-11 | Each call writes one audit row; stored bodies contain no full token or email; a query stores a null request body; an HTML `502` stores as a JSON string; a forced audit failure leaves the call's outcome unchanged. | REQ-29, F-05 |
| AC-12 | The configured handler's `PooledConnectionIdleTimeout` is below 60 s. | ACME-11 |
| AC-13 | A refused connection (nothing listening) on the first attempt returns `NotSent`, and no audit row records an HTTP status. | N-03 |
| AC-14 | `503`, then `429` with `Retry-After: 30` → `Unknown("possible-earlier-attempt")`. `503`, then `401` → `Unknown`. A refused connection on every attempt → `NotSent`. | DEC-18 |
| AC-15 | With `ExpiresAt` reached while waiting for a retry, no further attempt is made: the result is `Unknown("expired-during-retry")`; with `ExpiresAt` already past, no request is sent and the result is `NotSent`. | DEC-04, N-06 |

## 12. Tests

- **Unit:** JSON against the Appendix A examples; `SastClockHelper`; formatter golden tests and property tests (always 40 characters, printable ASCII, single asterisk at 4/8/13); every row of section 7; `AcmeBodyRedactionHelper`.
- **Pipeline:** a fake `HttpMessageHandler` (not Moq on `SendAsync`) with `FakeTimeProvider` for AC-07 to AC-10.
- **Integration:** against the stub: `tok_approve`, `tok_decline_51`, the hang trigger (with a short test timeout, spec 07) and the `429` triggers.

## 13. Resolved decisions

Decided by the user on 2026-12-21.

| Question | Decision |
|---|---|
| Retries and total timeout | Max 2 retries on `429`/`5xx`; 60 s total. |
| Invalid API key | Immediate alert (`Error` log, `acme.misconfigured`; alarm in SOLUTION.md). |
| Where `IAcmeClientService` lives (Q-04) | Application port, taking domain entities. |
| More than one Worker (Q-06) | One Worker; the limit is per instance and documented as 20 ÷ N. |

## 14. Implementation checklist

- [x] Missing wire records, following the existing names
- [x] `SastClockHelper`, `AcmePaymentRequestBuilderService`, `AcmeResponseHelper`
- [x] `AsciiTransliterationHelper` with the explicit map; formatter rules and startup validation
- [x] `AcmeClientService` implementing the port; pipeline values replace the shell's; registered only with `withAcmeClient: true`
- [x] Migration `AllowNullAcmeRequestBody` (`acme_interactions.request_body` nullable)
- [x] Audit recorder and redactor
- [x] Telemetry
- [x] Unit, pipeline and integration tests, REQ-tagged
- [x] Export the build sessions to `ai/sessions/` (redacted)
- [x] Suggested commit message in `ai/commit-notes.md`
