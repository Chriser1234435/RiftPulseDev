import assert from "node:assert/strict";
import test from "node:test";
import { requestDailyWheelDiscount } from "../../packages/shared/src/daily-wheel-paddle.ts";

const input = {
  apiKey: "paddle-test-secret",
  environment: "live" as const,
  accountId: "account-1",
  prizeKey: "premium_yearly" as const,
  prizeLabel: "Premium Yearly",
  priceId: "pri_yearly",
  spunAt: 1_800_000_000_000,
};

function paddleDiscount(overrides: Record<string, unknown> = {}) {
  return {
    id: "dsc_01234567890123456789012345",
    status: "active",
    mode: "standard",
    code: "RPWINNER25",
    enabled_for_checkout: true,
    type: "percentage",
    amount: "100",
    recur: false,
    usage_limit: 1,
    restrict_to: ["pri_yearly"],
    times_used: 0,
    ...overrides,
  };
}

test("creates a live, one-use wheel discount scoped to the winning price", async () => {
  let requestedUrl = "";
  let requestedInit: RequestInit | undefined;
  const result = await requestDailyWheelDiscount(input, async (url, init) => {
    requestedUrl = String(url);
    requestedInit = init;
    return Response.json({ data: paddleDiscount() }, { status: 201 });
  });

  assert.deepEqual(result, {
    ok: true,
    discount: { id: "dsc_01234567890123456789012345", code: "RPWINNER25" },
  });
  assert.equal(requestedUrl, "https://api.paddle.com/discounts");
  assert.equal(requestedInit?.method, "POST");
  const headers = new Headers(requestedInit?.headers);
  assert.equal(headers.get("authorization"), "Bearer paddle-test-secret");
  const body = JSON.parse(String(requestedInit?.body));
  assert.equal(body.mode, "standard");
  assert.equal(body.enabled_for_checkout, true);
  assert.equal(body.type, "percentage");
  assert.equal(body.amount, "100");
  assert.equal(body.recur, false);
  assert.equal(body.usage_limit, 1);
  assert.deepEqual(body.restrict_to, ["pri_yearly"]);
  assert.equal(body.code, undefined, "Paddle generates the customer-facing code");
  assert.deepEqual(body.custom_data, {
    riftpulse_account_id: "account-1",
    riftpulse_wheel_prize: "premium_yearly",
    riftpulse_wheel_spun_at: 1_800_000_000_000,
  });
});

test("uses Paddle sandbox when the selected environment is sandbox", async () => {
  let requestedUrl = "";
  const result = await requestDailyWheelDiscount({ ...input, environment: "sandbox" }, async url => {
    requestedUrl = String(url);
    return Response.json({ data: paddleDiscount() }, { status: 201 });
  });
  assert.equal(requestedUrl, "https://sandbox-api.paddle.com/discounts");
  assert.equal(result.ok, true);
});

test("does not issue a code if Paddle returns a recurring, reusable, or wrongly scoped discount", async () => {
  const cases = [
    { recur: true },
    { usage_limit: 2 },
    { restrict_to: ["pri_monthly"] },
    { mode: "custom" },
    { amount: "99" },
  ];
  for (const override of cases) {
    const result = await requestDailyWheelDiscount(input, async () =>
      Response.json({ data: paddleDiscount(override) }, { status: 201 }));
    assert.equal(result.ok, false);
    if (!result.ok) assert.equal(result.reason, "invalid_response");
  }
});

test("treats Paddle HTTP failures as retryable coupon-delivery failures", async () => {
  const result = await requestDailyWheelDiscount(input, async () =>
    Response.json({ error: { code: "permission_denied", detail: "Missing discounts.write" }, meta: { request_id: "req_123" } }, { status: 403 }));
  assert.deepEqual(result, {
    ok: false,
    reason: "http_error",
    status: 403,
    code: "permission_denied",
    type: undefined,
    message: "Missing discounts.write",
    requestId: "req_123",
  });
});

test("treats Paddle network failures as retryable coupon-delivery failures", async () => {
  const result = await requestDailyWheelDiscount(input, async () => {
    throw new TypeError("network unavailable");
  });
  assert.deepEqual(result, { ok: false, reason: "network_error", errorName: "TypeError" });
});
