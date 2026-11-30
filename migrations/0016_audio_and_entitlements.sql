PRAGMA foreign_keys = ON;

-- Audio configuration and assets are account-owned. Premium is only granted
-- by trusted server-side billing/admin paths; clients cannot submit a tier.
CREATE TABLE IF NOT EXISTS account_entitlements (
  account_id TEXT PRIMARY KEY NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  tier TEXT NOT NULL DEFAULT 'free' CHECK (tier IN ('free', 'premium')),
  status TEXT NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'past_due', 'canceled', 'revoked')),
  source TEXT NOT NULL DEFAULT 'default',
  external_subscription_id TEXT,
  external_customer_id TEXT,
  updated_at TEXT NOT NULL
);

-- Existing and future accounts receive an explicit Free entitlement.
INSERT OR IGNORE INTO account_entitlements (account_id, tier, status, source, updated_at)
SELECT id, 'free', 'active', 'default', updated_at FROM accounts;
CREATE TRIGGER IF NOT EXISTS trg_accounts_default_audio_entitlement
AFTER INSERT ON accounts
BEGIN
  INSERT OR IGNORE INTO account_entitlements (account_id, tier, status, source, updated_at)
  VALUES (NEW.id, 'free', 'active', 'default', NEW.updated_at);
END;

CREATE TABLE IF NOT EXISTS audio_settings (
  account_id TEXT PRIMARY KEY NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  config_json TEXT NOT NULL DEFAULT '{}',
  updated_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS audio_assets (
  id TEXT PRIMARY KEY NOT NULL,
  account_id TEXT NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  object_key TEXT NOT NULL UNIQUE,
  name TEXT NOT NULL,
  mime_type TEXT NOT NULL CHECK (mime_type = 'audio/wav'),
  bytes INTEGER NOT NULL CHECK (bytes BETWEEN 44 AND 10485760),
  duration_ms INTEGER NOT NULL CHECK (duration_ms BETWEEN 1 AND 15000),
  sha256 TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_audio_assets_account_created ON audio_assets(account_id, created_at DESC);

CREATE TABLE IF NOT EXISTS audio_storage_usage (
  account_id TEXT PRIMARY KEY NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  asset_count INTEGER NOT NULL DEFAULT 0 CHECK (asset_count >= 0),
  used_bytes INTEGER NOT NULL DEFAULT 0 CHECK (used_bytes >= 0)
);

CREATE TABLE IF NOT EXISTS audio_global_storage_usage (
  id INTEGER PRIMARY KEY CHECK (id = 1),
  total_bytes INTEGER NOT NULL DEFAULT 0 CHECK (total_bytes BETWEEN 0 AND 8589934592)
);
INSERT OR IGNORE INTO audio_global_storage_usage (id, total_bytes) VALUES (1, 0);

CREATE TABLE IF NOT EXISTS audio_monthly_usage (
  account_id TEXT NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  month_key TEXT NOT NULL,
  uploads INTEGER NOT NULL DEFAULT 0 CHECK (uploads >= 0),
  class_a_ops INTEGER NOT NULL DEFAULT 0 CHECK (class_a_ops >= 0),
  class_b_ops INTEGER NOT NULL DEFAULT 0 CHECK (class_b_ops >= 0),
  PRIMARY KEY (account_id, month_key)
);

CREATE TABLE IF NOT EXISTS audio_global_monthly_usage (
  month_key TEXT PRIMARY KEY NOT NULL,
  class_a_ops INTEGER NOT NULL DEFAULT 0 CHECK (class_a_ops >= 0),
  class_b_ops INTEGER NOT NULL DEFAULT 0 CHECK (class_b_ops >= 0)
);

-- Existing accounts get Free entitlements/storage rows; future accounts do too.
INSERT OR IGNORE INTO account_entitlements (account_id, tier, status, source, updated_at)
SELECT id, 'free', 'active', 'default', CURRENT_TIMESTAMP FROM accounts;
INSERT OR IGNORE INTO audio_storage_usage (account_id)
SELECT id FROM accounts;

CREATE TRIGGER IF NOT EXISTS audio_account_entitlement_init
AFTER INSERT ON accounts
BEGIN
  INSERT OR IGNORE INTO account_entitlements (account_id, tier, status, source, updated_at)
  VALUES (NEW.id, 'free', 'active', 'default', CURRENT_TIMESTAMP);
END;

CREATE TRIGGER IF NOT EXISTS audio_account_storage_init
AFTER INSERT ON accounts
BEGIN
  INSERT OR IGNORE INTO audio_storage_usage (account_id) VALUES (NEW.id);
END;

-- Database-side checks make account storage and the global safety ceiling atomic
-- even when two uploads arrive at nearly the same time.
CREATE TRIGGER IF NOT EXISTS audio_free_quota_before_insert
BEFORE INSERT ON audio_assets
WHEN COALESCE((
  SELECT tier FROM account_entitlements
  WHERE account_id = NEW.account_id AND status = 'active'
), 'free') <> 'premium'
AND (
  COALESCE((SELECT asset_count FROM audio_storage_usage WHERE account_id = NEW.account_id), 0) >= 5
  OR COALESCE((SELECT used_bytes FROM audio_storage_usage WHERE account_id = NEW.account_id), 0) + NEW.bytes > 20971520
  OR NEW.bytes > 3145728
  OR NEW.duration_ms > 8000
)
BEGIN
  SELECT RAISE(ABORT, 'free_audio_quota_exceeded');
END;

CREATE TRIGGER IF NOT EXISTS audio_premium_quota_before_insert
BEFORE INSERT ON audio_assets
WHEN COALESCE((
  SELECT tier FROM account_entitlements
  WHERE account_id = NEW.account_id AND status = 'active'
), 'free') = 'premium'
AND (
  COALESCE((SELECT asset_count FROM audio_storage_usage WHERE account_id = NEW.account_id), 0) >= 25
  OR COALESCE((SELECT used_bytes FROM audio_storage_usage WHERE account_id = NEW.account_id), 0) + NEW.bytes > 262144000
)
BEGIN
  SELECT RAISE(ABORT, 'premium_audio_quota_exceeded');
END;

CREATE TRIGGER IF NOT EXISTS audio_asset_usage_after_insert
AFTER INSERT ON audio_assets
BEGIN
  INSERT INTO audio_storage_usage (account_id, asset_count, used_bytes)
  VALUES (NEW.account_id, 1, NEW.bytes)
  ON CONFLICT(account_id) DO UPDATE SET
    asset_count = asset_count + 1,
    used_bytes = used_bytes + NEW.bytes;
  UPDATE audio_global_storage_usage SET total_bytes = total_bytes + NEW.bytes WHERE id = 1;
END;

CREATE TRIGGER IF NOT EXISTS audio_asset_usage_after_delete
AFTER DELETE ON audio_assets
BEGIN
  UPDATE audio_storage_usage SET
    asset_count = MAX(0, asset_count - 1),
    used_bytes = MAX(0, used_bytes - OLD.bytes)
  WHERE account_id = OLD.account_id;
  UPDATE audio_global_storage_usage SET total_bytes = MAX(0, total_bytes - OLD.bytes) WHERE id = 1;
END;
