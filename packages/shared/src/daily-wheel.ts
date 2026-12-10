export type DailyWheelPrizeKey = "none" | "tts_24h" | "premium_monthly" | "premium_yearly";

export const DAILY_WHEEL_ROLL_RANGE = 370_000;

export const DAILY_WHEEL_PRIZES: Record<DailyWheelPrizeKey, { label: string; odds: string }> = {
  none: { label: "No prize this time", odds: "94.8997%" },
  tts_24h: { label: "24-Hour TTS Pass", odds: "1 in 20" },
  premium_monthly: { label: "Premium Monthly", odds: "1 in 1,000" },
  premium_yearly: { label: "Premium Yearly", odds: "1 in 370,000" },
};

export function selectDailyWheelPrize(roll: number): DailyWheelPrizeKey {
  if (!Number.isSafeInteger(roll) || roll < 0 || roll >= DAILY_WHEEL_ROLL_RANGE) {
    throw new RangeError("Daily wheel roll must be an integer from 0 to 369999.");
  }
  if (roll < 1) return "premium_yearly";
  if (roll < 371) return "premium_monthly";
  if (roll < 18_871) return "tts_24h";
  return "none";
}

export function buildDailyWheelDiscountPayload(input: {
  accountId: string;
  prizeKey: Exclude<DailyWheelPrizeKey, "none">;
  prizeLabel: string;
  priceId: string;
  spunAt: number;
}): Record<string, unknown> {
  if (!input.accountId || !input.priceId || !Number.isSafeInteger(input.spunAt) || input.spunAt < 0) {
    throw new TypeError("A valid account, Paddle price, and spin timestamp are required.");
  }

  return {
    description: "RiftPulse Daily Wheel - " + input.prizeLabel + " - " + input.spunAt,
    enabled_for_checkout: true,
    mode: "standard",
    type: "percentage",
    amount: "100",
    recur: false,
    usage_limit: 1,
    restrict_to: [input.priceId],
    custom_data: {
      riftpulse_account_id: input.accountId,
      riftpulse_wheel_prize: input.prizeKey,
      riftpulse_wheel_spun_at: input.spunAt,
    },
    // Omit the code field so Paddle generates a unique customer-facing code.
  };
}

export function parseDailyWheelDiscountResponse(value: unknown, expectedPriceId: string): { id: string; code: string } | null {
  if (!expectedPriceId || !value || typeof value !== "object" || Array.isArray(value)) return null;
  const data = (value as Record<string, unknown>).data;
  if (!data || typeof data !== "object" || Array.isArray(data)) return null;
  const row = data as Record<string, unknown>;
  const restrictTo = row.restrict_to;
  if (row.status !== "active" || typeof row.id !== "string" || !/^dsc_[a-z0-9]{26}$/i.test(row.id)
    || typeof row.code !== "string" || !/^[A-Za-z0-9]{1,32}$/.test(row.code)
    || row.enabled_for_checkout !== true || row.mode !== "standard"
    || row.type !== "percentage" || String(row.amount) !== "100"
    || row.recur !== false || row.usage_limit !== 1
    || !Array.isArray(restrictTo) || restrictTo.length !== 1 || restrictTo[0] !== expectedPriceId) {
    return null;
  }
  return { id: row.id, code: row.code };
}
