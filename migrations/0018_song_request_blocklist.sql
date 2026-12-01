-- Account-scoped Beat Saber song request blocklist.
CREATE TABLE IF NOT EXISTS song_request_blocklist (
  id TEXT PRIMARY KEY NOT NULL,
  account_id TEXT NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  beatsaver_key TEXT NOT NULL,
  song_name TEXT NOT NULL,
  created_at TEXT NOT NULL,
  UNIQUE(account_id, beatsaver_key)
);
CREATE INDEX IF NOT EXISTS idx_song_request_blocklist_account
  ON song_request_blocklist(account_id, created_at DESC);
