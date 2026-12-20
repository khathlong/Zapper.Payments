---
name: acme-integration
description: Acme Pay quirks and rules. Use when touching the Acme client, contracts, webhooks, signatures, CardAcceptorName or the stub.
---

# Acme Pay integration

## Contracts
- Payment API and Payment Advice are PascalCase (`AcmeJson.PascalCase`); Transaction Status is camelCase (`AcmeJson.CamelCase`).
- Statuses and enum-like fields are strings. Acme adds values (`Processing`, `Other`) and fields without notice.
- `Acme.Stub` keeps its own contracts. Never share code with it.

## Outcomes
- Approved only when the response code is `00`. `TransactionStatus: Success` with another code is a decline.
- On timeout the outcome is unknown: query `/apirttq/query/Merchant/{MerchantID}`. Never resubmit under a new `TransactionID`.
- 409 `E09` returns the `TransactionID` that already holds the RRN, not the one submitted.
- `AuthAmount` can be less than `Amount`.
- Reversals and refunds arrive only on Transaction Status, matched by `rrn`; `transactionAmount` is that event's amount.
- Timestamps are SAST without offset: apply a fixed +02:00.

## CardAcceptorName (FNB)
- Exactly 40 characters, space-padded, ASCII only.
- 1-23 `Facilitator*SubMerchant` (asterisk only at position 4, 8 or 13), 24-36 city, 37-38 region, 39-40 country.
- `InvariantGlobalization` is on, so `string.Normalize` does nothing: transliterate accents explicitly.

## Authentication
- Advice: HTTP Basic (`BasicAuthVerifier`). Transaction Status: `x-signature`, Base64 HMAC-SHA256 (`HmacSignatureVerifier`).
- HMAC is over the exact raw bytes: read the body before any model binding.
- Accept current and previous secrets; compare in fixed time.
- The appendix worked example is a mandatory test (`HmacSignatureVerifierTests`). Keep it passing.

## Limits
- 20 requests per second per account, shared by submissions and queries. Responses can take 30 s. Idle connections close at 60 s.
