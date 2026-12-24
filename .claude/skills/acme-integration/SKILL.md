---
name: acme-integration
description: Acme Pay quirks and anti-corruption rules. Use when writing or testing code that builds, sends, receives, maps or simulates Acme messages - AcmeClientService and its resilience pipeline, outcome mapping, Payment Advice or Transaction Status webhooks and signatures, CardAcceptorName, or Acme.Stub and its triggers.
---
# Acme Pay integration (specs 02, 03, 07; the code may not have caught up with them yet)
## Anti-corruption layer
- Only `Infrastructure/Acme` knows wire types; it returns `GatewayOutcome` or `MappedNotification`. Only the Worker
  calls Acme. `Acme.Stub` shares no code. Webhook auth is in `Api/Security`; the Api never reads payload fields.
- Casing: payment request/response, transaction query and **Payment Advice PascalCase**; **Transaction Status
  camelCase**. Unknown fields are ignored. Status-like fields are strings. Times are SAST, no offset (fixed +02:00).
- **Approved only when the code is `00`.** Resends reuse the `TransactionID`. A timeout is never retried: query.
## Outcome mapping: top to bottom, first match wins; unrecognised is `Unknown`, never `Declined`
1. Submit, past `ExpiresAt` before the first attempt → `NotSent(0)`
2. Connection never opened (no byte written) → `NotSent(1 s)`
3. Timeout, or connection lost after writing → `Unknown`
4. `200`, unreadable or no `ResponseDetail.Code` → `Unknown`
5. `200` `Processing` → query: `Pending`; submit: `Unknown`
6. `200` code `00` → `Approved` (`AuthAmount ?? Amount`)
7. `200` other code, status `Success`/`Failure`/`Complete` → `Declined`; any other status → `Unknown`
8. `404` on query → `NotFound`; `409 E09` on submit → `ReferenceInUse` (the ID already holding the RRN)
9. `429` given up or `Retry-After` > 5 s → `NotSent(Retry-After)`; limiter or circuit rejection → `NotSent(1 s)`
10. `401`/`403` → `Misconfigured`; `400` → `Rejected`; anything else → `Unknown`

**Could it have reached Acme?** If any attempt in the call wrote the request and got `5xx`, `408`, a timeout or a lost
connection, the result cannot be `NotSent`, `Misconfigured` or `Rejected`: it is `Unknown` (`503` then `429` → `Unknown`).
**Expiry deadline.** Check `Payment.ExpiresAt` before **every** attempt, after any limiter wait. Passed: no more
attempts; `NotSent(0)` if none was made, else `Unknown("expired-during-retry")`. Queries have no deadline.
**Pipeline** (shared): total 60 s → retry (2; only `429`/`5xx`) → breaker → token bucket (1 token per
1/`ACME_MAX_REQUESTS_PER_SECOND` s) → concurrency 40 → attempt 35 s. Idle connections dropped at 50 s.
## Webhooks
- Advice: Basic auth; `Amount` is the **requested** amount, never the authorised one; wrong `MerchantID` → parked;
  found by `TransactionID`. Dedupe: `TransactionID|RequestType|ResponseCode|SystemsTraceAuditNumber`.
- Status: found by `rrn` = `OrderNumber`; dedupe `transactionUUID`; applied only if `isApproved` and `txResultCode` `00`.
- `FixedTimeEquals`, current or previous secret. In the inbox before `200` (duplicates and parked too).
- HMAC-SHA256 over the **exact raw bytes**, Base64, `x-signature`. Worked example (mandatory test), body on one line:
  - secret `k7Qf2mZr9XpL4vNcA8sTgH3wYbE6dJ5u`, signature `KURAJlPrV3BWvWzsGBgr0EzClUSfu3itG62dM5Lqy/Y=`
  - `{"transactionUUID":"7f3a9c12-4b8e-4d21-9f0a-6c5e2d81b4a7","transactionType":"Reversal","transactionDateTime":"2026-03-04T08:02:11.417","rrn":"MR43851259","transactionAmount":1999,"currencyCode":"ZAR","txResultCode":"00","isApproved":true}`
## CardAcceptorName (FNB): exactly 40, upper case, printable ASCII, space-padded
- 1-23 `FACILITATOR_NAME*TradingName` (asterisk at 4, 8 or 13, checked at startup), 24-36 city, 37-38 region, 39-40 country.
- `string.Normalize` does nothing here (`InvariantGlobalization`): upper-case, then an **explicit map**:
  `ÀÁÂÃÄÅĀĄ`→A `Æ`→AE `ÇĆČ`→C `ÐĎ`→D `ÈÉÊËĒĘĚ`→E `Ğ`→G `ÌÍÎÏĪ`→I `ŁĽ`→L `ÑŃŇ`→N `ÒÓÔÕÖØŌ`→O `Œ`→OE
  `ŔŘ`→R `ŚŠŞ`→S `ßẞ`→SS `ŤŢ`→T `Þ`→TH `ÙÚÛÜŪŮ`→U `ÝŸ`→Y `ŹŻŽ`→Z
- Then: other non-printable-ASCII → space; `*` in the trading name → space; collapse spaces; trim.
- Golden (`·` = space):
  - Cafe del Sol, Cape Town, WC → `ZAP*CAFE·DEL·SOL·······CAPE·TOWN····WCZA`
  - Café Señora Rosa, Johannesburg, GP → `ZAP*CAFE·SENORA·ROSA···JOHANNESBURG·GPZA`
  - The Very Long Trading Name Ltd, Port Elizabeth Central, EC → `ZAP*THE·VERY·LONG·TRADIPORT·ELIZABETECZA`
  - Straße*Bäckerei, Knysna, WC → `ZAP*STRASSE·BACKEREI···KNYSNA·······WCZA`
## Stub triggers (spec 07): the token sets the outcome, the last four digits of the amount set the transport
- Tokens: `tok_approve` `00`; `tok_decline_51`, `tok_decline_05`, `tok_retryable_91` (codes `51`, `05`, `91`);
  `tok_duplicate_advice` (Advice ×3); `tok_partial_auth` (`AuthAmount` half); `tok_advice_first` (Advice before response).
- `7777` approved, hang, **no** Advice; `7779` Advice sent, then hang; `7778` hang, nothing recorded, query `404`.
- `4290` one `429` (`Retry-After` 1); `4291` four of them; `4292` one `429` (`Retry-After` 30); `5030` always `503`.
- Hang: `ACME_STUB_HANG_SECONDS` 45 (tests: 5 against a 2 s client timeout). Refund or reverse by `reference` with
  `POST /_stub/transaction-status`; inspect with `GET /_stub/transactions/{id}`.
