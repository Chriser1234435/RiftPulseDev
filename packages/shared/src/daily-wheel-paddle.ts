import {
  buildDailyWheelDiscountPayload,
  parseDailyWheelDiscountResponse,
  type DailyWheelPrizeKey,
} from "./daily-wheel.ts";

export type DailyWheelDiscountRequest = {
  apiKey: string;
  environment: "live" | "sandbox";
  accountId: string;
  prizeKey: Exclude<DailyWheelPrizeKey, "none">;
  prizeLabel: string;
  priceId: string;
  spunAt: number;
};

export type DailyWheelDiscountCreation =
  | { ok: true; discount: { id: string; code: string } }
  | {
      ok: false;
      reason: "http_error" | "invalid_response" | "network_error";
      status?: number;
      code?: unknown;
      type?: unknown;
      message?: string;
      requestId?: unknown;
      errorName?: string;
    };

function objectValue(value: unknown): Record<string, unknown> | null {
  return value && typeof value === "object" && !Array.isArray(value)
    ? value as Record<string, unknown>
    : null;
}

export async function requestDailyWheelDiscount(
  input: DailyWheelDiscountRequest,
  fetcher: typeof fetch = fetch,
): Promise<DailyWheelDiscountCreation> {
  if (!input.apiKey.trim() || !input.priceId.trim()) {
    return { ok: false, reason: "invalid_response", message: "Paddle credentials or price configuration are missing." };
  }

  const apiBase = input.environment === "live" ? "https://api.paddle.com" : "https://sandbox-api.paddle.com";
  let response: Response;
  try {
    response = await fetcher(apiBase + "/discounts", {
      method: "POST",
      headers: {
        authorization: "Bearer " + input.apiKey,
        accept: "application/json",
        "content-type": "application/json",
      },
      body: JSON.stringify(buildDailyWheelDiscountPayload({
        accountId: input.accountId,
        prizeKey: input.prizeKey,
        prizeLabel: input.prizeLabel,
        priceId: input.priceId,
        spunAt: input.spunAt,
      })),
    });
  } catch (error) {
    return {
      ok: false,
      reason: "network_error",
      errorName: error instanceof Error ? error.name : "unknown",
    };
  }

  const payload = objectValue(await response.json().catch(() => null));
  if (!response.ok) {
    const error = objectValue(payload?.error);
    const meta = objectValue(payload?.meta);
    const message = typeof error?.detail === "string" ? error.detail
      : typeof error?.message === "string" ? error.message : undefined;
    return {
      ok: false,
      reason: "http_error",
      status: response.status,
      code: error?.code,
      type: error?.type,
      message: message?.slice(0, 240),
      requestId: meta?.request_id,
    };
  }

  const discount = parseDailyWheelDiscountResponse(payload, input.priceId);
  if (!discount) {
    const data = objectValue(payload?.data);
    return {
      ok: false,
      reason: "invalid_response",
      message: "Paddle returned a discount that does not match the one-use RiftPulse wheel reward requirements.",
      code: data?.id,
      type: data?.type,
    };
  }

  return { ok: true, discount };
}
