#!/usr/bin/env bash
# Runs every demo scenario of ai/specs/08-demo-script.md against the compose stack.
# Needs Docker, bash, curl and jq. Exits 0 only if every scenario passes.
set -uo pipefail
cd "$(dirname "$0")" || exit 1
# Compose reads the secrets from .env; a clean checkout starts from the test values in the template.
[ -f .env ] || cp .env.example .env

API=http://localhost:5080
STUB=http://localhost:5090
RUN=$(date +%s)
DECLINED_MESSAGE="There was not enough money in the account."

for tool in docker curl jq; do
  command -v "$tool" >/dev/null || { echo "demo.sh needs $tool on the PATH" >&2; exit 1; }
done
# jq on Windows ends lines with CRLF.
jq() { command jq "$@" | tr -d '\r'; }

PASSED=0
FAILED=0
STUB_STOPPED=0
trap '[ "$STUB_STOPPED" = 1 ] && docker compose start acme-stub >/dev/null 2>&1' EXIT

# --- stack -------------------------------------------------------------------

healthy() {
  curl -fsS --max-time 5 "$API/health/ready" >/dev/null 2>&1 \
    && curl -fsS --max-time 5 "$STUB/health" >/dev/null 2>&1
}

start_stack() {
  docker compose up --build --wait && return 0
  # Older Compose versions report the migrator's normal exit as a failure under --wait.
  [ "$(docker compose ps -a --format '{{.ExitCode}}' migrator | tr -d '\r')" = 0 ] || return 1
  DEADLINE=$((SECONDS + 120))
  wait_until healthy
}

# --- helpers -----------------------------------------------------------------

# Retries the command every second until it succeeds or the scenario's DEADLINE passes.
wait_until() {
  until "$@"; do
    [ "$SECONDS" -lt "$DEADLINE" ] || return 1
    sleep 1
  done
}

# Sends a request and sets HTTP (status code) and BODY. $1 method, $2 URL, $3 JSON body.
request() {
  local response
  response=$(curl -sS --max-time 10 -X "$1" "$2" -H 'Content-Type: application/json' \
    ${3:+-d "$3"} -w $'\n%{http_code}')
  HTTP=${response##*$'\n'}
  BODY=${response%$'\n'*}
}

# $1 appPaymentId, $2 customer, $3 amount
submit() {
  request POST "$API/payments" "$(jq -nc --arg id "$1" --arg customer "$2" --argjson amount "$3" \
    '{appPaymentId: $id, customerId: $customer, subMerchantId: "ZAP0004182", amount: $amount}')"
}

# Submits a new payment and fails unless it is accepted.
accept() {
  submit "$@"
  [ "$HTTP" = 202 ] || { ACTUAL="HTTP $HTTP on submit"; return 1; }
}

describe_payment() {
  ACTUAL=$(jq -r '[.status,
      (if .authorisedAmount then "authorised \(.authorisedAmount)" else empty end),
      (if .refundedAmount > 0 then "refunded \(.refundedAmount)" else empty end)] | join(", ")' \
    <<<"$BODY" 2>/dev/null)
  [ "$HTTP" = 200 ] || ACTUAL="HTTP $HTTP"
}

# $1 appPaymentId, $2 jq condition on the payment
payment_is() {
  request GET "$API/payments/$1"
  describe_payment
  [ "$HTTP" = 200 ] && jq -e "$2" <<<"$BODY" >/dev/null
}

expect() { wait_until payment_is "$1" "$2"; }

# Read-only evidence from our database.
sql() {
  docker compose exec -T -e PGOPTIONS='-c default_transaction_read_only=on' postgres \
    psql -U payments -d payments -At -c "$1" </dev/null | tr -d '\r'
}

transaction_id() { sql "select transaction_id from payments where app_payment_id = '$1'"; }

payment_status() { sql "select status from payments where app_payment_id = '$1'"; }

# $1 TransactionID, $2 jq condition on the stub's record
stub_record() {
  request GET "$STUB/_stub/transactions/$1"
  [ "$HTTP" = 200 ] && jq -e "$2" <<<"$BODY" >/dev/null
}

advice_rows() {
  sql "select count(*) from inbox_messages
       where source = 'PaymentAdvice' and dedupe_key like '$1|%' and status = 'Processed'"
}

# $1 TransactionID, $2 deliveries: the stub has sent them all and we have processed the Advice.
advice_processed() {
  stub_record "$1" ".adviceDeliveries == $2" && [ "$(advice_rows "$1")" -ge 1 ]
}

status_processed() {
  [ "$(sql "select count(*) from inbox_messages
            where source = 'TransactionStatus' and dedupe_key = '$1' and status = 'Processed'")" = 1 ]
}

# Has the stub send a Transaction Status webhook. $1 appPaymentId, $2 type, $3 amount. Sets UUID.
adjust() {
  request GET "$API/payments/$1"
  local reference
  reference=$(jq -r .reference <<<"$BODY")
  request POST "$STUB/_stub/transaction-status" "$(jq -nc --arg reference "$reference" --arg type "$2" \
    --argjson amount "$3" '{reference: $reference, type: $type, amount: $amount}')"
  UUID=$(jq -r .transactionUuid <<<"$BODY")
  jq -e .delivered <<<"$BODY" >/dev/null || { ACTUAL="$2 webhook not delivered (HTTP $HTTP)"; return 1; }
}

# --- scenarios ---------------------------------------------------------------

approved() {
  local id="demo-approved-$RUN"
  accept "$id" cust-approve 1999 || return 1
  expect "$id" '.status == "Approved" and .authorisedAmount == 1999'
}

declined() {
  local id="demo-declined-$RUN"
  accept "$id" cust-decline 1999 || return 1
  expect "$id" ".status == \"Declined\" and .message == \"$DECLINED_MESSAGE\" and .retryable == false" \
    || return 1
  ACTUAL="Declined, not retryable"
}

submitted_twice() {
  local id="demo-twice-$RUN" first second reference
  submit "$id" cust-approve 1999
  first=$HTTP
  reference=$(jq -r .reference <<<"$BODY")
  submit "$id" cust-approve 1999
  second=$HTTP
  [ "$(jq -r .reference <<<"$BODY")" = "$reference" ] || second="$second (other reference)"
  submit "$id" cust-approve 2999
  ACTUAL="$first, $second, $HTTP"
  [ "$ACTUAL" = "202, 200, 409" ]
}

duplicate_advice() {
  local id="demo-duplicate-$RUN" txid rows events
  accept "$id" cust-duplicate-advice 1999 || return 1
  txid=$(transaction_id "$id")
  wait_until advice_processed "$txid" 3 || { ACTUAL="Advice not processed"; return 1; }
  expect "$id" '.status == "Approved"' || return 1
  rows=$(sql "select count(*) from inbox_messages
              where source = 'PaymentAdvice' and dedupe_key like '$txid|%'")
  events=$(sql "select count(*) from payment_events e join payments p on p.id = e.payment_id
                where p.app_payment_id = '$id' and e.source = 'PaymentAdvice'")
  ACTUAL="Approved, $rows inbox, $events event"
  [ "$rows" = 1 ] && [ "$events" = 1 ]
}

# (a) The Advice beats the response. (b) A refund arrives before the approval is known.
out_of_order() {
  local id="demo-advice-first-$RUN" txid
  accept "$id" cust-advice-first 1999 || return 1
  expect "$id" '.status == "Approved" and .authorisedAmount == 1999' || return 1

  id="demo-early-refund-$RUN"
  accept "$id" cust-approve 17777 || return 1
  txid=$(transaction_id "$id")
  wait_until stub_record "$txid" '.submissions >= 1' || { ACTUAL="never reached Acme"; return 1; }
  adjust "$id" Refund 17777 || return 1
  wait_until status_processed "$UUID" || { ACTUAL="refund not processed"; return 1; }
  payment_is "$id" '.status == "Processing"' || { ACTUAL="$ACTUAL before approval"; return 1; }
  expect "$id" '.status == "Refunded" and .refundedAmount == 17777' || return 1
  ACTUAL="Approved; then Refunded"
}

reversed() {
  local id="demo-reversed-$RUN"
  accept "$id" cust-approve 2500 || return 1
  expect "$id" '.status == "Approved"' || return 1
  adjust "$id" Reversal 2500 || return 1
  expect "$id" '.status == "Reversed"' || return 1
  ACTUAL="Reversed"
}

refunded() {
  local id="demo-refunded-$RUN"
  accept "$id" cust-approve 5000 || return 1
  expect "$id" '.status == "Approved"' || return 1
  adjust "$id" Refund 1500 || return 1
  expect "$id" '.status == "PartiallyRefunded" and .refundedAmount == 1500' || return 1
  ACTUAL="PartiallyRefunded 1500"
}

timed_out() { [ "$(payment_status "$1")" = Unknown ]; }

timeout_then_query() {
  local id="demo-timeout-$RUN" txid
  accept "$id" cust-approve 27777 || return 1
  txid=$(transaction_id "$id")
  wait_until timed_out "$id" || { ACTUAL="no timeout recorded"; return 1; }
  payment_is "$id" '.status == "Processing"' || return 1
  expect "$id" '.status == "Approved" and .authorisedAmount == 27777' || return 1
  stub_record "$txid" '.submissions >= 1' || return 1
  ACTUAL="Approved, $(jq -r .submissions <<<"$BODY") submission"
  [ "$ACTUAL" = "Approved, 1 submission" ]
}

partial_advice_only() {
  local id="demo-partial-$RUN" txid
  accept "$id" cust-partial 27779 || return 1
  txid=$(transaction_id "$id")
  wait_until advice_processed "$txid" 1 || { ACTUAL="Advice not processed"; return 1; }
  payment_is "$id" '.status == "Approved" and .authorisedAmount == null' \
    || { ACTUAL="$ACTUAL after the Advice"; return 1; }
  expect "$id" '.status == "Approved" and .authorisedAmount == 13889' || return 1
  ACTUAL="null, then 13889"
}

never_charge_late() {
  local id="demo-late-$RUN" sent
  STUB_STOPPED=1
  docker compose stop acme-stub >/dev/null 2>&1 || { ACTUAL="could not stop the stub"; return 1; }
  accept "$id" cust-approve 1999 || return 1
  sleep 70
  docker compose start acme-stub >/dev/null 2>&1 || { ACTUAL="could not start the stub"; return 1; }
  STUB_STOPPED=0
  DEADLINE=$((SECONDS + 90))
  wait_until healthy || { ACTUAL="stub did not come back"; return 1; }
  expect "$id" '.status == "Failed"' || return 1
  sent=$(sql "select count(*) from acme_interactions i join payments p on p.id = i.payment_id
              where p.app_payment_id = '$id' and i.http_status is not null")
  ACTUAL="Failed, $sent sent"
  [ "$sent" = 0 ]
}

# Sub-merchant: approved, declined, reversals, refunds (count and value each), then net.
SEEDED='{"ZAP0004182":[2,6999,1,2500,0,0,1,1500,5499],
         "ZAP0004183":[2,5500,0,0,1,2500,0,0,3000],
         "ZAP0004184":[1,1000,0,0,0,0,0,0,1000]}'

daily_summary() {
  request GET "$API/reports/daily-summary?date=2026-12-20"
  [ "$HTTP" = 200 ] || { ACTUAL="HTTP $HTTP"; return 1; }
  local differing
  differing=$(jq -r --argjson expected "$SEEDED" '
    (.lines | map({(.subMerchantId): [.approvedCount, .approvedValue, .declinedCount, .declinedValue,
       .reversalCount, .reversalValue, .refundCount, .refundValue, .netValue]}) | add // {}) as $actual
    | [$expected | to_entries[] | select($actual[.key] != .value) | .key] | join(" ")' <<<"$BODY")
  ACTUAL=${differing:+differs: $differing}
  ACTUAL=${ACTUAL:-3 lines match}
  [ -z "$differing" ]
}

# --- run ---------------------------------------------------------------------

row() { printf '%-4s%-34s%-13s%-29s%-29s%s\n' "$@"; }

# $1 number, $2 title, $3 requirement, $4 expected, $5 function, $6 timeout in seconds
scenario() {
  local result=PASS
  ACTUAL=""
  DEADLINE=$((SECONDS + ${6:-90}))
  if "$5"; then
    PASSED=$((PASSED + 1))
  else
    result=FAIL
    FAILED=$((FAILED + 1))
  fi
  row "$1" "$2" "$3" "$4" "${ACTUAL:-no result}" "$result"
}

print_summary_for() {
  echo
  echo "== Daily summary for $1 (SAST)"
  request GET "$API/reports/daily-summary?date=$1"
  jq . <<<"$BODY"
}

start_stack || { echo "Services did not become healthy" >&2; docker compose ps -a >&2; exit 1; }

echo
row "#" Scenario Requirement Expected Actual Result
scenario 1  "Approved"                     REQ-17 "Approved, authorised 1999"  approved
scenario 2  "Declined"                     REQ-18 "Declined, not retryable"    declined
scenario 3  "Same payment twice"           REQ-19 "202, 200, 409"              submitted_twice
scenario 4  "Duplicate notifications"      REQ-20 "Approved, 1 inbox, 1 event" duplicate_advice
scenario 5  "Notifications out of order"   REQ-21 "Approved; then Refunded"    out_of_order 150
scenario 6  "Reversal"                     REQ-22 "Reversed"                   reversed
scenario 7  "Refund"                       REQ-23 "PartiallyRefunded 1500"     refunded
scenario 8  "Timeout"                      REQ-24 "Approved, 1 submission"     timeout_then_query 150
scenario 9  "Partial, response lost"       DEC-15 "null, then 13889"           partial_advice_only 150
scenario 10 "Never charge late"            DEC-04 "Failed, 0 sent"             never_charge_late
scenario 11 "Daily summary for 2026-12-20" REQ-30 "3 lines match"              daily_summary

print_summary_for 2026-12-20
# SAST is UTC+2 all year.
print_summary_for "$(jq -nr 'now + 7200 | strftime("%Y-%m-%d")')"

echo
echo "Summary: $PASSED passed, $FAILED failed"
[ "$FAILED" = 0 ]
