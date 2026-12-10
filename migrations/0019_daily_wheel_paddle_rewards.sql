-- Persist Paddle reward delivery for the account's latest daily wheel spin.
ALTER TABLE daily_wheel_spins
  ADD COLUMN reward_status TEXT NOT NULL DEFAULT 'none'
  CHECK (reward_status IN ('none', 'pending', 'creating', 'issued', 'failed'));

ALTER TABLE daily_wheel_spins ADD COLUMN paddle_discount_id TEXT;
ALTER TABLE daily_wheel_spins ADD COLUMN coupon_code TEXT
  CHECK (coupon_code IS NULL OR length(coupon_code) BETWEEN 1 AND 32);
ALTER TABLE daily_wheel_spins ADD COLUMN coupon_attempt_started_at_ms INTEGER
  CHECK (coupon_attempt_started_at_ms IS NULL OR coupon_attempt_started_at_ms >= 0);

-- Earlier mystery-preview spins had no claimable reward.
UPDATE daily_wheel_spins
SET prize_key = 'none',
    prize_label = 'No prize this time',
    reward_status = 'none'
WHERE prize_key = 'mystery_preview';
