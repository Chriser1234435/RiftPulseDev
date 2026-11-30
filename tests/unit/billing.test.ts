import assert from "node:assert/strict";
import test from "node:test";
import { verifyPaddleSignature } from "../../src/billing.ts";

async function signedHeader(payload: string, secret: string, timestamp: number): Promise<string> {
  const key = await crypto.subtle.importKey("raw", new TextEncoder().encode(secret),
    { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  const signature = await crypto.subtle.sign("HMAC", key,
    new TextEncoder().encode(timestamp + ":" + payload));
  const digest = Array.from(new Uint8Array(signature),
    byte => byte.toString(16).padStart(2, "0")).join("");
  return "ts=" + timestamp + ";h1=" + digest;
}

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

test("Paddle webhook signature rejects stale timestamps and malformed headers", async () => {
  const payload = JSON.stringify({ event_id: "evt_old" });
  const secret = "pdl_ntfset_test_only";
  const stale = await signedHeader(payload, secret, Math.floor(Date.now() / 1000) - 600);
  assert.equal(await verifyPaddleSignature(payload, stale, secret), false);
  assert.equal(await verifyPaddleSignature(payload, "ts=bad;h1=abc", secret), false);
});
