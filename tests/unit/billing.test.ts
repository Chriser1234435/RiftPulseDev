import assert from "node:assert/strict";
import test from "node:test";
import { parsePaddlePrice, verifyPaddleSignature } from "../../src/billing.ts";

async function signedHeader(payload: string, secret: string, timestamp: number): Promise<string> {
  const key = await crypto.subtle.importKey("raw", new TextEncoder().encode(secret),
    { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  const signature = await crypto.subtle.sign("HMAC", key,
    new TextEncoder().encode(timestamp + ":" + payload));
  const digest = Array.from(new Uint8Array(signature),
    byte => byte.toString(16).padStart(2, "0")).join("");
  return "ts=" + timestamp + ";h1=" + digest;
}

const premiumPrice = {
  id: "pri_test_premium",
  status: "active",
  unit_price: { amount: "1299", currency_code: "USD" },
  billing_cycle: { interval: "month", frequency: 1 },
};
const premiumYearlyPrice = {
  id: "pri_test_premium_yearly",
  status: "active",
  unit_price: { amount: "12990", currency_code: "USD" },
  billing_cycle: { interval: "year", frequency: 1 },
};

const ttsPassPrice = {
  id: "pri_test_tts_pass",
  status: "active",
  unit_price: { amount: "299", currency_code: "USD" },
  billing_cycle: null,
};

test("Paddle webhook signature accepts an authentic recent payload", async () => {
  const payload = JSON.stringify({ event_id: "evt_test", event_type: "transaction.completed" });
  const secret = "pdl_ntfset_test_only";
  const header = await signedHeader(payload, secret, Math.floor(Date.now() / 1000));
  assert.equal(await verifyPaddleSignature(payload, header, secret), true);
});

test("Paddle webhook signature rejects modified payloads and incorrect secrets", async () => {
  const payload = JSON.stringify({ event_id: "evt_test" });
  const secret = "pdl_ntfset_test_only";
  const header = await signedHeader(payload, secret, Math.floor(Date.now() / 1000));
  assert.equal(await verifyPaddleSignature(payload + " ", header, secret), false);
  assert.equal(await verifyPaddleSignature(payload, header, "pdl_ntfset_wrong"), false);
});

test("Paddle webhook signature rejects timestamps outside the five-second replay window", async () => {
  const payload = JSON.stringify({ event_id: "evt_old" });
  const secret = "pdl_ntfset_test_only";
  const stale = await signedHeader(payload, secret, Math.floor(Date.now() / 1000) - 6);
  assert.equal(await verifyPaddleSignature(payload, stale, secret), false);
  assert.equal(await verifyPaddleSignature(payload, "ts=bad;h1=abc", secret), false);
});

test("Paddle Premium price requires an active one-month recurring price and formats minor units", () => {
  const result = parsePaddlePrice(premiumPrice, "pri_test_premium", "premium_monthly");
  assert.equal(result?.formatted, "$12.99");
  assert.equal(result?.interval, "month");
});


test("Paddle Premium yearly price requires an active one-year recurring price", () => {
  const result = parsePaddlePrice(premiumYearlyPrice, "pri_test_premium_yearly", "premium_yearly");
  assert.equal(result?.formatted, "$129.90");
  assert.equal(result?.interval, "year");
});

test("Paddle TTS pass requires an active one-time price", () => {
  const result = parsePaddlePrice(ttsPassPrice, "pri_test_tts_pass", "tts_24h");
  assert.equal(result?.formatted, "$2.99");
  assert.equal(result?.interval, null);
});

test("Paddle price validation rejects archived, mismatched, and unsupported billing cycles", () => {
  assert.equal(parsePaddlePrice({ ...premiumPrice, status: "archived" }, "pri_test_premium", "premium_monthly"), null);
  assert.equal(parsePaddlePrice({ ...premiumPrice, billing_cycle: { interval: "year", frequency: 1 } }, "pri_test_premium", "premium_monthly"), null);
  assert.equal(parsePaddlePrice({ ...premiumYearlyPrice, billing_cycle: { interval: "month", frequency: 1 } }, "pri_test_premium_yearly", "premium_yearly"), null);
  assert.equal(parsePaddlePrice({ ...premiumPrice, billing_cycle: { interval: "month", frequency: 3 } }, "pri_test_premium", "premium_monthly"), null);
  assert.equal(parsePaddlePrice({ ...ttsPassPrice, billing_cycle: { interval: "day", frequency: 1 } }, "pri_test_tts_pass", "tts_24h"), null);
  assert.equal(parsePaddlePrice({ ...premiumPrice, unit_price: { amount: "12.99", currency_code: "USD" } }, "pri_test_premium", "premium_monthly"), null);
  assert.equal(parsePaddlePrice(premiumPrice, "pri_other", "premium_monthly"), null);
});
