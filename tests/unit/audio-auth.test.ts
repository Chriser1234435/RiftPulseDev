import assert from "node:assert/strict";
import test from "node:test";
import { resolveAudioAccountId } from "../../src/audio.ts";
import { createDeveloperSessionToken } from "../../src/developer-session.ts";

test("audio settings authenticate through the connected Railway Better Auth session", async t => {
  const originalFetch = globalThis.fetch;
  let forwarded: Request | null = null;
  globalThis.fetch = async input => {
    forwarded = input instanceof Request ? input : new Request(input);
    return Response.json({ user: { id: "account-123" }, session: { id: "session-1" } });
  };
  t.after(() => { globalThis.fetch = originalFetch; });

  const request = new Request("https://app.riftpulse.me/api/v1/audio", {
    headers: {
      cookie: "better-auth.session_token=signed-session",
      origin: "https://app.riftpulse.me",
      host: "app.riftpulse.me",
    },
  });
  const accountId = await resolveAudioAccountId(request, {
    APP_BASE_URL: "https://app.riftpulse.me",
    RAILWAY_API_URL: "https://riftpulse-api-development.up.railway.app",
  });

  assert.equal(accountId, "account-123");
  assert.ok(forwarded);
  assert.equal(forwarded.url, "https://riftpulse-api-development.up.railway.app/api/auth/get-session");
  assert.equal(forwarded.headers.get("cookie"), "better-auth.session_token=signed-session");
  assert.equal(forwarded.headers.get("x-forwarded-host"), "app.riftpulse.me");
  assert.equal(forwarded.headers.get("x-forwarded-proto"), "https");
});

test("audio settings do not call Railway without a browser session cookie", async t => {
  const originalFetch = globalThis.fetch;
  let called = false;
  globalThis.fetch = async () => {
    called = true;
    return Response.json({ user: { id: "should-not-be-used" } });
  };
  t.after(() => { globalThis.fetch = originalFetch; });

  const accountId = await resolveAudioAccountId(
    new Request("https://app.riftpulse.me/api/v1/audio"),
    { RAILWAY_API_URL: "https://riftpulse-api-development.up.railway.app" },
  );
  assert.equal(accountId, null);
  assert.equal(called, false);
});

test("audio settings fail closed when the upstream session is invalid", async t => {
  const originalFetch = globalThis.fetch;
  globalThis.fetch = async () => Response.json({ user: null, session: null }, { status: 200 });
  t.after(() => { globalThis.fetch = originalFetch; });

  const accountId = await resolveAudioAccountId(
    new Request("https://app.riftpulse.me/api/v1/audio", {
      headers: { cookie: "better-auth.session_token=invalid" },
    }),
    { APP_BASE_URL: "https://app.riftpulse.me", RAILWAY_API_URL: "https://riftpulse-api-development.up.railway.app" },
  );
  assert.equal(accountId, null);
});
test("audio settings resolve the signed developer dashboard session", async () => {
  const email = "chrismeten0@gmail.com";
  const env = {
    DEVELOPER_EMAILS: email,
    DEVELOPER_SESSION_SECRET: "developer-session-secret-for-audio-tests-0123456789",
    DB: {
      prepare(query: string) {
        return {
          values: [] as unknown[],
          bind(...values: unknown[]) { this.values = values; return this; },
          async first() {
            if (query.includes("SELECT id FROM user")) return { id: "developer-account-1" };
            if (query.includes("SELECT status FROM accounts")) return { status: "active" };
            return null;
          },
          async run() { return { success: true }; },
        };
      },
    },
  };
  const token = await createDeveloperSessionToken(env as never, email);
  assert.ok(token);
  const accountId = await resolveAudioAccountId(
    new Request("https://app.riftpulse.me/api/v1/audio/config", {
      headers: { cookie: "riftpulse_developer_session=" + token },
    }),
    env as never,
  );
  assert.equal(accountId, "developer-account-1");
});