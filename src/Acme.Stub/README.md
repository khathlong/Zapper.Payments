# Acme Pay stub

A stand-in for Acme Pay, written from the brief's appendix. It shares no code with the service and keeps everything in
memory, so a restart forgets all transactions.

## Endpoints
| Endpoint | Purpose |
|---|---|
| `POST /api/payment` | Submit (bearer `ACME_API_KEY`) |
| `GET /apirttq/query/Merchant/{merchantId}?TransactionID=` or `?OrderNumber=` | Query (same bearer token); 404 if unknown |
| `POST /_stub/transaction-status` | Demo control: send a signed Reversal or Refund |
| `GET /health` | 200 once listening |

## Card token triggers
| Token | Behaviour |
|---|---|
| `tok_approve` (and any unlisted token) | `Success` + `00`, Advice sent once |
| `tok_decline_51` | `Success` + `51` (insufficient funds) |
| `tok_decline_05` | `Success` + `05` (do not honour) |
| `tok_retryable_91` | `Success` + `91` (issuer unavailable) |
| `tok_duplicate_advice` | Approved; Advice delivered 3 times |
| `tok_out_of_order` | Approved; Advice delayed 20 s (`ACME_STUB_OUT_OF_ORDER_DELAY_SECONDS`) so a refund can arrive first |
| `tok_partial_auth` | Approved with `AuthAmount` = half of `Amount` |

## Amount triggers (last three digits, in cents)
| Ending | Behaviour |
|---|---|
| `999` | Hangs for 35 s. The query says `Processing`, then approved. **No Advice is sent**, so only a query resolves it. |
| `429` | First call per `TransactionID` returns 429 `E29` with `Retry-After: 1` |
| `503` | Always 503 `E50` |

## Other behaviour
- The same `TransactionID` within 24 h replays the stored outcome, without a new Advice.
- A reused first 12 characters of `OrderNumber` returns 409 `E09` with the original `TransactionID`.
- More than 20 requests in a second returns 429.
- Requests are checked strictly (400 `E01`): `MerchantID`, required fields, `CardAcceptorName` exactly 40 characters,
  and any asterisk at position 4, 8 or 13.
- A webhook that is not answered with 200 is resent three times, 2 s apart.

## Sending a reversal or refund
```bash
curl -X POST http://localhost:5090/_stub/transaction-status \
  -H 'Content-Type: application/json' \
  -d '{"rrn":"ZP0000000001","amount":500,"type":"Refund"}'
```
`type` is `Refund` (default) or `Reversal`. Pass the returned `transactionUuid` again to simulate a redelivery.
The RRN is not checked, so anomalies can be provoked deliberately.
