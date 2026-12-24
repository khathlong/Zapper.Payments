# Acme Pay stub

A stand-in for Acme Pay, written from the brief's appendix. It shares no code with the service and keeps everything in
memory, so a restart forgets all transactions.

## Endpoints
| Endpoint | Purpose |
|---|---|
| `POST /api/payment` | Submit (bearer `ACME_API_KEY`) |
| `GET /apirttq/query/Merchant/{merchantId}?TransactionID=` or `?OrderNumber=` | Query (same bearer token); 404 if unknown |
| `GET /_stub/transactions/{transactionId}` | Demo control: what the stub recorded for an ID |
| `POST /_stub/transaction-status` | Demo control: send a signed Reversal or Refund |
| `GET /health` | 200 once listening |

## Card token triggers (the token decides the outcome)
| Token | Behaviour |
|---|---|
| `tok_approve` (and any unlisted token) | `Success` + `00`, Advice sent once |
| `tok_decline_51` | `Success` + `51` "There was not enough money in the account.", Advice sent once |
| `tok_decline_05` | `Success` + `05` "Your bank declined this payment.", Advice sent once |
| `tok_retryable_91` | `Success` + `91` "The bank could not be reached. Please try again.", Advice sent once |
| `tok_duplicate_advice` | Approved; Advice delivered 3 times |
| `tok_partial_auth` | Approved with `AuthAmount` = half of `Amount` (rounded down); the Advice carries the requested `Amount` |
| `tok_advice_first` | Approved; the Advice is sent and acknowledged before the response, which is then held 2 s |

## Amount triggers (last four digits, in cents; the amount decides the transport)
| Ending | Behaviour |
|---|---|
| `7777` | Recorded as **approved**, then held for `ACME_STUB_HANG_SECONDS`. **No Advice is sent.** The query says `Processing` during the hang, then approved. |
| `7779` | Recorded with the token's outcome, **Advice sent**, then held for `ACME_STUB_HANG_SECONDS`. |
| `7778` | Held for `ACME_STUB_HANG_SECONDS`; **nothing is recorded** and the query returns 404. |
| `4290` | 429 `E29` with `Retry-After: 1` on the first call per `TransactionID`, then approved |
| `4291` | 429 with `Retry-After: 1` on the first 4 calls per `TransactionID`, then approved |
| `4292` | 429 with `Retry-After: 30` on the first call, then approved |
| `5030` | Always 503 `E50` |

Amounts that end in these digits trigger the behaviour whatever the token: 17777 hangs, 1999 does not.

## Settings
| Variable | Default | Purpose |
|---|---|---|
| `ACME_STUB_HANG_SECONDS` | `45` | How long hang triggers hold the response. Keep it above the client's 35 s timeout. |
| `ACME_STUB_ADVICE_DELAY_MS` | `200` | Delay before an Advice is sent |
| `ACME_STUB_ADVICE_URL`, `ACME_STUB_STATUS_URL`, credentials | from compose and `.env` | Webhook targets and secrets |

## Other behaviour
- The same `TransactionID` within 24 h replays the stored outcome, with the same `ReconID`, without a new charge or
  Advice.
- A reused first 12 characters of `OrderNumber` returns 409 `E09` with the original `TransactionID`.
- More than 20 requests in a second (payment and query together) returns 429 with `Retry-After: 1`.
- Requests are checked strictly (400 `E01`): `MerchantID`, required fields, `CardAcceptorName` exactly 40 characters,
  and any asterisk at position 4, 8 or 13.
- A webhook that is not answered with 200 is resent three times, 2 s apart.
- Every response and notification carries an extra field, `StubVersion` (`stubVersion` in camelCase), which clients
  must ignore.

## Demo controls
```bash
curl http://localhost:5090/_stub/transactions/<TransactionID>
```
Returns `transactionId`, `submissions` (requests received), `charged` (an approval was recorded; a replay is not a
second charge), `outcome` (the response code), `reconId` and `adviceDeliveries` (Advice POSTs sent). An unknown ID
gives zero counts and a null outcome.

```bash
curl -X POST http://localhost:5090/_stub/transaction-status \
  -H 'Content-Type: application/json' \
  -d '{"reference":"ZP0000000001","type":"Refund","amount":500,"approved":true}'
```
`reference` is the value `GET /payments/{id}` returns. `type` is `Refund` (default) or `Reversal`; `approved` defaults
to true. Send the returned `transactionUuid` back to redeliver the identical event. The reference is not checked, so
anomalies can be provoked deliberately.
