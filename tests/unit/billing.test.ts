import assert from "node:assert/strict";
import test from "node:test";
import { verifyStripeSignature } from "../../src/billing.ts";

async function signedHeader(payload: string, secret: string, timestamp: number): Promise<string> {
  const key = await crypto.subtle.importKey("raw", new TextEncoder().encode(secret),
    { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  const signature = await crypto.subtle.sign("HMAC", key,
    new TextEncoder().encode(timestamp + "." + payload));
  const digest = Array.from(new Uint8Array(signature),
    byte => byte.toString(16).padStart(2, "0")).join("");
  return "t=" + timestamp + ",v1=" + digest;
}

test("Stripe webhook signature accepts an authentic recent payload", async () => {
  const payload = JSON.stringify({ type: "customer.subscription.updated", data: { object: { id: "sub_test" } } });
  const secret = "whsec_riftpulse_test_only";
  const header = await signedHeader(payload, secret, Math.floor(Date.now() / 1000));
  assert.equal(await verifyStripeSignature(payload, header, secret), true);
});

test("Stripe webhook signature rejects a modified payload and a wrong secret", async () => {
  const payload = JSON.stringify({ id: "evt_test" });
  const secret = "whsec_riftpulse_test_only";
  const header = await signedHeader(payload, secret, Math.floor(Date.now() / 1000));
  assert.equal(await verifyStripeSignature(payload + " ", header, secret), false);
  assert.equal(await verifyStripeSignature(payload, header, "whsec_wrong"), false);
});

test("Stripe webhook signature rejects stale timestamps", async () => {
  const payload = JSON.stringify({ id: "evt_old" });
  const secret = "whsec_riftpulse_test_only";
  const header = await signedHeader(payload, secret, Math.floor(Date.now() / 1000) - 600);
  assert.equal(await verifyStripeSignature(payload, header, secret), false);
});