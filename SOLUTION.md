# Solution

Sections marked *to be written* follow once the features exist.

## Design and trade-offs
*To be written.*

## Data model
*To be written.*

## Assumptions
- The app request identifies the customer, not a card, so each customer has exactly one active card (enforced by a
  partial unique index on `stored_cards.customer_id`).

## Simulated Acme behaviour
See [src/Acme.Stub/README.md](src/Acme.Stub/README.md).

## AWS deployment
*To be written.*

## AI workflow and tools
*To be written.* Working artefacts are in `ai/`.

## How AI-generated work was validated
*To be written.*
