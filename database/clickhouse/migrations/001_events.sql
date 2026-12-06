CREATE DATABASE IF NOT EXISTS {database};
CREATE TABLE IF NOT EXISTS {database}.analytics_events
(
 event_id UUID,
 company_id UUID,
 event_type LowCardinality(String),
 occurred_at DateTime64(3, 'UTC'),
 entity_id String,
 actor_user_id String,
 supplier_id String,
 product_id String,
 quantity_micros Int64,
 unit LowCardinality(String),
 metadata_json String
)
ENGINE = ReplacingMergeTree
PARTITION BY toYYYYMM(occurred_at)
ORDER BY (company_id, event_id);
