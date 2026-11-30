-- One active daily wheel result per account.
-- The next-spin timestamp is committed by the server and enforced atomically.
CREATE TABLE IF NOT EXISTS daily_wheel_spins (
  account_id TEXT PRIMARY KEY NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  segment_index INTEGER NOT NULL CHECK (segment_index BETWEEN 0 AND 7),
  prize_key TEXT NOT NULL DEFAULT 'mystery_preview' CHECK (length(prize_key) BETWEEN 1 AND 40),
  prize_label TEXT NOT NULL DEFAULT 'Mystery reward' CHECK (length(prize_label) BETWEEN 1 AND 80),
  spun_at_ms INTEGER NOT NULL CHECK (spun_at_ms >= 0),
  next_spin_at_ms INTEGER NOT NULL CHECK (next_spin_at_ms > spun_at_ms)
);
CREATE INDEX IF NOT EXISTS idx_daily_wheel_next_spin
  ON daily_wheel_spins(next_spin_at_ms);