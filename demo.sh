#!/usr/bin/env bash
# Starts the stack and exercises what exists today. Service scenarios are added with their specs.
set -euo pipefail
cd "$(dirname "$0")"

API=http://localhost:5080
STUB=http://localhost:5090
# Read the same overrides that compose reads.
if [ -f .env ]; then set -a; . ./.env; set +a; fi
KEY=${ACME_API_KEY:-sk_test_local_only}
MERCHANT=${ACME_MERCHANT_ID:-8B67BF88-BB8D-4EB5-ADFC-0F5C97C7ED67}

wait_healthy() {
  # Older Compose versions report the migrator's normal exit as a failure under --wait.
  docker compose up --build --wait && return 0
  for _ in $(seq 1 60); do
    [ "$(docker compose ps --format '{{.Service}} {{.Health}}' | grep -cE '^(api|acme-stub|worker) healthy$')" = 3 ] && return 0
    sleep 2
  done
  echo "Services did not become healthy" >&2
  docker compose ps >&2
  return 1
}

# $1 card token, $2 amount in cents
pay() {
  local order="D$(date +%s)$((RANDOM % 10))"  # 12 characters: the whole RRN
  local name
  name=$(printf '%-23s%-13s%-2s%-2s' 'ZAP*CAFE DEL SOL' 'CAPE TOWN' 'WC' 'ZA')
  curl -sS -X POST "$STUB/api/payment" \
    -H "Authorization: Bearer $KEY" -H 'Content-Type: application/json' \
    -d "{\"MessageHeader\":{\"MessageDateTime\":\"2026-03-01T13:56:36.533\",\"MessageID\":\"demo-$order\",\"Channel\":\"App\"},\"PaymentRequest\":{\"MerchantID\":\"$MERCHANT\",\"TransactionID\":\"demo-$order\",\"OrderNumber\":\"$order\",\"Amount\":$2,\"CurrencyCode\":\"ZAR\",\"PaymentService\":\"CardNotPresent\",\"Card\":{\"Token\":\"$1\"},\"CardOnFileScenario\":\"CIT\",\"SubMerchantID\":\"ZAP0004182\",\"MerchantCategoryCode\":\"5812\",\"CardAcceptorName\":\"$name\"}}"
  echo
}

wait_healthy
echo "== API readiness";          curl -sS "$API/health/ready"; echo
echo "== Stub: approved";         pay tok_approve 1999
echo "== Stub: declined (51)";    pay tok_decline_51 2500
echo
echo "The stub now sends Payment Advice to the API, which answers 404 until the webhook spec is built."
echo "API docs: $API/scalar"
