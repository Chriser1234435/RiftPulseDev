PRAGMA foreign_keys = ON;

-- Access passes are account-owned. A pass is a time-limited feature grant,
-- separate from the account-wide Premium subscription entitlement.
CREATE TABLE IF NOT EXISTS account_passes (
  id TEXT PRIMARY KEY NOT NULL,
  account_id TEXT NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  pass_key TEXT NOT NULL,
  source TEXT NOT NULL DEFAULT 'paddle',
  status TEXT NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'expired', 'revoked')),
  external_transaction_id TEXT UNIQUE,
  starts_at TEXT NOT NULL,
  expires_at TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_account_passes_active
  ON account_passes(account_id, pass_key, status, expires_at);

-- Deduplicate Paddle notifications so webhook retries cannot grant the same
-- pass twice or overwrite a newer subscription state.
CREATE TABLE IF NOT EXISTS paddle_webhook_events (
  event_id TEXT PRIMARY KEY NOT NULL,
  event_type TEXT NOT NULL,
  occurred_at TEXT,
  processed_at TEXT NOT NULL
);


-- Keep the last Paddle subscription event per account so delayed webhook
-- deliveries cannot roll an account back to an older subscription state.
CREATE TABLE IF NOT EXISTS paddle_subscription_state (
  account_id TEXT PRIMARY KEY NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  subscription_id TEXT NOT NULL,
  occurred_at TEXT NOT NULL,
  event_id TEXT NOT NULL
);
