-- Daily payment summary for merchant settlement (spec 06, ADR-004).
-- One line per sub-merchant and currency. Money is in minor units. This file is the only copy of the query: the
-- API embeds it, and it runs as it is in psql:
--
--   docker compose exec -T postgres \
--     psql -U payments -d payments -v report_date=2026-12-20 < docs/sql/daily-summary.sql

WITH
-- The SAST day as UTC bounds: from 00:00 +02:00 to the next 00:00 +02:00, whatever the session's time zone.
day AS (
    SELECT
        ((:'report_date')::date::timestamp - interval '2 hours') AT TIME ZONE 'UTC' AS starts_at,
        ((:'report_date')::date::timestamp + interval '22 hours') AT TIME ZONE 'UTC' AS ends_at
),

-- Approved, and the bank's authorised amount is known. Nothing is settled on an unconfirmed amount.
confirmed AS (
    SELECT id, sub_merchant_id, currency_code, requires_attention, authorised_amount, outcome_at
    FROM payments
    WHERE status IN ('Approved', 'PartiallyRefunded', 'Refunded', 'Reversed')
      AND authorised_amount IS NOT NULL
),

-- One row per payment approved on the day, valued at what was authorised.
approved AS (
    SELECT c.id AS payment_id, c.sub_merchant_id, c.currency_code, c.requires_attention, c.authorised_amount AS value
    FROM confirmed c, day d
    WHERE c.outcome_at >= d.starts_at AND c.outcome_at < d.ends_at
),

-- One row per payment declined on the day, valued at what was requested.
declined AS (
    SELECT p.id AS payment_id, p.sub_merchant_id, p.currency_code, p.requires_attention, p.amount AS value
    FROM payments p, day d
    WHERE p.status = 'Declined'
      AND p.outcome_at >= d.starts_at AND p.outcome_at < d.ends_at
),

-- One row per reversal that happened on the day, whenever the payment was approved.
reversals AS (
    SELECT c.id AS payment_id, c.sub_merchant_id, c.currency_code, c.requires_attention, e.amount AS value
    FROM payment_events e
    JOIN confirmed c ON c.id = e.payment_id
    CROSS JOIN day d
    WHERE e.event_type = 'Reversed'
      AND e.occurred_at >= d.starts_at AND e.occurred_at < d.ends_at
),

-- One row per refund that happened on the day; each partial refund counts.
refunds AS (
    SELECT c.id AS payment_id, c.sub_merchant_id, c.currency_code, c.requires_attention, e.amount AS value
    FROM payment_events e
    JOIN confirmed c ON c.id = e.payment_id
    CROSS JOIN day d
    WHERE e.event_type = 'Refunded'
      AND e.occurred_at >= d.starts_at AND e.occurred_at < d.ends_at
),

-- Payments created on the day whose outcome, or authorised amount, is still not known.
unresolved AS (
    SELECT p.id AS payment_id, p.sub_merchant_id, p.currency_code, p.requires_attention, 0::bigint AS value
    FROM payments p, day d
    WHERE p.created_at >= d.starts_at AND p.created_at < d.ends_at
      AND (p.status IN ('Pending', 'Submitted', 'Unknown')
        OR (p.status IN ('Approved', 'PartiallyRefunded', 'Refunded', 'Reversed') AND p.authorised_amount IS NULL))
),

contributions AS (
    SELECT 'approved' AS kind, * FROM approved
    UNION ALL SELECT 'declined', * FROM declined
    UNION ALL SELECT 'reversal', * FROM reversals
    UNION ALL SELECT 'refund', * FROM refunds
    UNION ALL SELECT 'unresolved', * FROM unresolved
),

totals AS (
    SELECT
        sub_merchant_id,
        currency_code,
        count(*) FILTER (WHERE kind = 'approved') AS approved_count,
        coalesce(sum(value) FILTER (WHERE kind = 'approved'), 0) AS approved_value,
        count(*) FILTER (WHERE kind = 'declined') AS declined_count,
        coalesce(sum(value) FILTER (WHERE kind = 'declined'), 0) AS declined_value,
        count(*) FILTER (WHERE kind = 'reversal') AS reversal_count,
        coalesce(sum(value) FILTER (WHERE kind = 'reversal'), 0) AS reversal_value,
        count(*) FILTER (WHERE kind = 'refund') AS refund_count,
        coalesce(sum(value) FILTER (WHERE kind = 'refund'), 0) AS refund_value,
        count(*) FILTER (WHERE kind = 'unresolved') AS unresolved_count
    FROM contributions
    GROUP BY sub_merchant_id, currency_code
),

-- Flagged payments behind any figure on the line, each counted once.
attention AS (
    SELECT
        sub_merchant_id,
        currency_code,
        count(DISTINCT payment_id) FILTER (WHERE requires_attention) AS attention_count
    FROM contributions
    GROUP BY sub_merchant_id, currency_code
)

SELECT
    t.sub_merchant_id,
    m.trading_name,
    t.currency_code,
    t.approved_count::int AS approved_count,
    t.approved_value::bigint AS approved_value,
    t.declined_count::int AS declined_count,
    t.declined_value::bigint AS declined_value,
    t.reversal_count::int AS reversal_count,
    t.reversal_value::bigint AS reversal_value,
    t.refund_count::int AS refund_count,
    t.refund_value::bigint AS refund_value,
    (t.approved_value - t.reversal_value - t.refund_value)::bigint AS net_value,
    t.unresolved_count::int AS unresolved_count,
    a.attention_count::int AS attention_count
FROM totals t
JOIN attention a USING (sub_merchant_id, currency_code)
JOIN sub_merchants m ON m.id = t.sub_merchant_id
ORDER BY t.sub_merchant_id, t.currency_code;
