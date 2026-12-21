import assert from "node:assert/strict";
import test from "node:test";
import worker from "../../src/index.ts";
import type { D1Database, D1PreparedStatement, D1Result, Env } from "../../src/env.ts";
import { createOAuthBasicAuthorization } from "../../packages/shared/src/oauth-state.ts";
import { DAILY_WHEEL_ROLL_RANGE, selectDailyWheelPrize, buildDailyWheelDiscountPayload, parseDailyWheelDiscountResponse } from "../../packages/shared/src/daily-wheel.ts";

type ChallengeRow = {
  id: string; device_id: string; platform: "pcvr" | "quest"; game_version: string;
  mod_version: string; code_digest: string | null; device_credential_digest: string | null; status: string;
  created_at: string; expires_at: string; claimed_at: string | null;
};

class FakeStatement implements D1PreparedStatement {
  private values: unknown[] = [];
  private readonly db: FakeD1;
  private readonly query: string;
  constructor(db: FakeD1, query: string) { this.db = db; this.query = query; }
  bind(...values: unknown[]): D1PreparedStatement { this.values = values; return this; }
  async first<T>(): Promise<T | null> {
    const q = this.query.toLowerCase();
    if (q.includes("select id from user where email")) {
      const [email] = this.values as [string];
      const found = this.db.users.get(email);
      return found ? ({ id: found.id } as T) : null;
    }
    if (q.includes("select status from accounts where id")) {
      const [id] = this.values as [string];
      const found = this.db.developerAccounts.get(id);
      return found ? ({ status: found.status } as T) : null;
    }
    if (q.includes("select provider from provider_oauth_states")) {
      return { provider: this.db.rootOAuthProvider } as T;
    }
    if (q.includes("select count(*) as count from pairing_challenges")) {
      const [deviceId, now] = this.values as [string, string];
      const count = [...this.db.challenges.values()].filter(row =>
        row.device_id === deviceId && row.status === "pending" && row.expires_at > now
      ).length;
      return { count } as T;
    }
    if (q.includes("select id from pairing_challenges where code_digest")) {
      const [digest, now] = this.values as [string, string];
      const found = [...this.db.challenges.values()].find(row =>
        row.code_digest === digest && row.status === "pending" && row.expires_at > now
      );
      return found ? ({ id: found.id } as T) : null;
    }
    if (q.includes("select pairing_challenges.id, pairing_challenges.status, pairing_challenges.expires_at")) {
      const [deviceId, pendingDigest, now, claimedDigest] = this.values as [string, string, string, string];
      const found = [...this.db.challenges.values()]
        .filter(row => row.device_id === deviceId && (
          (row.status === "pending" && row.device_credential_digest === pendingDigest && row.expires_at > now)
          || (row.status === "claimed" && this.db.deviceCredentialDigest === claimedDigest)
        ))
        .sort((a, b) => (a.status === "pending" ? 0 : 1) - (b.status === "pending" ? 0 : 1)
          || b.created_at.localeCompare(a.created_at))[0];
      return found ? ({ id: found.id, status: found.status, expires_at: found.expires_at } as T) : null;
    }
    if (q.includes("select status, expires_at, claimed_at from pairing_challenges")) {
      const [id] = this.values as [string];
      const found = this.db.challenges.get(id);
      return found ? ({ status: found.status, expires_at: found.expires_at, claimed_at: found.claimed_at } as T) : null;
    }
    if (q.includes("select devices.account_id as accountid from devices")) {
      const [digest] = this.values as [string];
      return digest === this.db.deviceCredentialDigest ? ({ accountId: this.db.deviceAccountId } as T) : null;
    }
    if (q.includes("select enabled from module_settings")) {
      const moduleKey = q.includes("'tts-sound-alerts'") ? "tts-sound-alerts" : "chat";
      return ({ enabled: this.db.moduleSettings.get(moduleKey)?.enabled ?? 1 } as T);
    }
    if (q.includes("select beatsaver_key as beatsaverkey, song_name as songname from song_requests")) {
      const [id, accountId] = this.values as [string, string];
      const row = this.db.songRequestRows.find(value => value.id === id);
      return row && accountId === this.db.deviceAccountId && ["queued", "playing"].includes(row.status)
        ? ({ beatsaverKey: row.beatsaverKey, songName: row.songName } as T) : null;
    }    if (q.includes("select id from song_requests where id = ?")) {
      const [id, accountId] = this.values as [string, string];
      const row = this.db.songRequestRows.find(value => value.id === id);
      return row && accountId === this.db.deviceAccountId && ["queued", "playing"].includes(row.status)
        ? ({ id: row.id } as T) : null;
    }
    if (q.includes("select id, provider, requester_name as requestername")) {
      const [id, accountId] = this.values as [string, string];
      const row = this.db.songRequestRows.find(value => value.id === id);
      return row && accountId === this.db.deviceAccountId ? ({
        id: row.id, provider: row.provider, requesterName: row.requesterName,
        beatsaverKey: row.beatsaverKey, songName: row.songName, status: row.status,
        resultCode: row.resultCode, createdAt: row.createdAt,
      } as T) : null;
    }
    if (q.includes("select enabled, settings_json from module_settings")) {
      const [, moduleKey] = this.values as [string, string];
      return (this.db.moduleSettings.get(moduleKey) ?? null) as T | null;
    }
    return null;
  }
  async run<T>(): Promise<D1Result<T>> {
    const q = this.query.toLowerCase();
    if (q.startsWith("insert or ignore into user")) {
      const [id, name, email] = this.values as [string, string, string, number, number, number];
      if (!this.db.users.has(email)) this.db.users.set(email, { id, name, email });
      return { success: true, meta: { changes: 1 } };
    }
    if (q.startsWith("insert or ignore into accounts")) {
      const [id] = this.values as [string, string, string];
      if (!this.db.developerAccounts.has(id)) this.db.developerAccounts.set(id, { status: "active" });
      return { success: true, meta: { changes: 1 } };
    }
    if (q.includes("insert into pairing_challenges")) {
      const [id, device_id, platform, game_version, mod_version, code_digest, device_credential_digest, created_at, expires_at] =
        this.values as [string, string, "pcvr" | "quest", string, string, string, string, string, string];
      this.db.challenges.set(id, {
        id, device_id, platform, game_version, mod_version, code_digest, device_credential_digest, status: "pending",
        created_at, expires_at, claimed_at: null,
      });
      return { success: true, meta: { changes: 1 } };
    }
    if (q.startsWith("update pairing_challenges")) {
      return { success: true, meta: { changes: 0 } };
    }
    if (q.startsWith("update song_requests set status = ?")) {
      const [status, _now, id, accountId] = this.values as [string, string, string, string];
      const row = this.db.songRequestRows.find(value => value.id === id);
      if (!row || accountId !== this.db.deviceAccountId || !["queued", "playing"].includes(row.status))
        return { success: true, meta: { changes: 0 } };
      row.status = status;
      return { success: true, meta: { changes: 1 } };
    }
    if (q.startsWith("insert or ignore into module_settings")) {
      const [, accountId, moduleKey] = this.values as [string, string, string, string];
      if (!this.db.moduleSettings.has(moduleKey)) this.db.moduleSettings.set(moduleKey, { enabled: 1, settings_json: "{}" });
      return { success: true, meta: { changes: 1 } };
    }
    if (q.startsWith("update module_settings set enabled")) {
      const [enabled, settingsJson, , , moduleKey] = this.values as [number, string, string, string, string];
      this.db.moduleSettings.set(moduleKey, { enabled, settings_json: settingsJson });
      return { success: true, meta: { changes: 1 } };
    }
    return { success: true, meta: { changes: 0 } };
  }
  async all<T>(): Promise<D1Result<T>> {
    const q = this.query.toLowerCase().replace(/\s+/g, " ");
    // Guard the D1 regression: correlated message-recency subqueries against
    // integration_health previously returned intermittent HTTP 500 in production.
    if (q.includes("from integration_health") && q.includes("(select max(received_at)")) {
      return { success: false, results: [] };
    }
    if (q.includes("from song_requests")) {
      const rows = q.includes("status in ('queued', 'playing')")
        ? this.db.songRequestRows.filter(row => ["queued", "playing"].includes(row.status))
        : q.includes("status in ('downloaded', 'played', 'rejected', 'failed')")
          ? this.db.songRequestRows.filter(row => ["downloaded", "played", "rejected", "failed"].includes(row.status))
          : this.db.songRequestRows;
      return { success: true, results: rows as T[] };
    }
    if (q.includes("from chat_messages") && q.includes("from provider_events")) {
      assert.match(q, /order by receivedat desc limit 100/);
      assert.ok(q.includes("union all"));
      assert.ok(q.includes("kind != 'viewer_count'"));
      assert.ok(q.includes("null as eventkind"), "ordinary chat rows must keep a null event kind");
      assert.ok(q.includes("kind as eventkind"), "provider events must retain their normalized kind");
      this.db.lastPanelQuery = this.query;
      this.db.lastPanelBindings = [...this.values];
      return { success: true, results: this.db.panelFeed as T[] };
    }
    if (q.includes("from integration_health") || q.includes("group by provider")) {
      return { success: true, results: [] };
    }
    return { success: true, results: [] };
  }
}

class FakeD1 implements D1Database {
  readonly challenges = new Map<string, ChallengeRow>();
  readonly users = new Map<string, { id: string; name: string; email: string }>();
  readonly developerAccounts = new Map<string, { status: string }>();
  lastPanelQuery = "";
  lastPanelBindings: unknown[] = [];
  readonly panelFeed: Array<{
    id: string; provider: string; channelName: string; senderName: string; text: string; receivedAt: string; eventKind?: string | null; badgesJson?: string;
  }> = [];
  rootOAuthProvider = "twitch";
  deviceCredentialDigest: string | null = null;
  deviceAccountId = "test-account";
  readonly moduleSettings = new Map<string, { enabled: number; settings_json: string }>();
  readonly songRequestRows: Array<{ id: string; provider: string; requesterName: string; beatsaverKey: string; songName: string | null; status: string; resultCode: string | null; createdAt: string }> = [];
  readonly songRequestRows: Array<{ id: string; provider: string; requesterName: string; beatsaverKey: string; songName: string | null; status: string; resultCode: string | null; createdAt: string }> = [];
  prepare(query: string): D1PreparedStatement { return new FakeStatement(this, query); }
  async batch<T>(_statements: D1PreparedStatement[]): Promise<D1Result<T>[]> { return []; }
}

test("OAuth client_secret_basic encoding form-encodes both credentials before Base64", () => {
  const header = createOAuthBasicAuthorization("client:id", "secret+with space");
  assert.equal(header.slice(0, 6), "Basic ");
  assert.equal(atob(header.slice(6)), "client%3Aid:secret%2Bwith+space");
});

const env = (): { DB: FakeD1; PAIRING_HMAC_KEY: string } => ({
  DB: new FakeD1(),
  PAIRING_HMAC_KEY: "unit-test-only-secret-not-for-production-32-bytes",
});

async function call(path: string, init: RequestInit = {}, bindings: Env = env()): Promise<Response> {
  return worker.fetch(new Request(`https://riftpulse.test${path}`, init), bindings);
}

test("serves current PCVR and Quest releases plus legacy Quest QMODs as binary downloads", async () => {
  const payload = "riftpulse-test-package";
  const requestedPaths: string[] = [];
  const bindings: Env = {
    DEVELOPER_EMAILS: "preview@example.com",
    ASSETS: {
      fetch: async request => {
        requestedPaths.push(new URL(request.url).pathname);
        return new Response(payload);
      },
    },
  };
  const filenames = [
    "RiftPulse.Pcvr-0.7.0.zip",
    "RiftPulse-PCVR-0.7.0-Bundle.zip",
    "RiftPulse.Pcvr-Core-0.7.0.zip",
    "RiftPulse.Pcvr-Chat-0.7.0.zip",
    "RiftPulse.Pcvr-BSR-0.7.0.zip",
    "RiftPulse.Pcvr-Audio-0.7.0.zip",
    "RiftPulse-Quest-1.40.8-Modular-0.7.0.zip",
    "RiftPulse-Quest-1.45.3-Modular-0.7.0.zip",
    "RiftPulse-Quest-1.40.8-Core-0.7.0.qmod",
    "RiftPulse-Quest-1.40.8-CHAT-0.7.0.qmod",
    "RiftPulse-Quest-1.40.8-BSR-0.7.0.qmod",
    "RiftPulse-Quest-1.40.8-AUDIO-0.7.0.qmod",
    "RiftPulse-Quest-1.45.3-Core-0.7.0.qmod",
    "RiftPulse-Quest-1.45.3-CHAT-0.7.0.qmod",
    "RiftPulse-Quest-1.45.3-BSR-0.7.0.qmod",
    "RiftPulse-Quest-1.45.3-AUDIO-0.7.0.qmod",
    "RiftPulse.Quest-1.45.3.qmod",
    "RiftPulse.Pcvr-0.4.3.zip",
    "RiftPulse.Pcvr-0.4.5.zip",
    "RiftPulse.Pcvr-0.4.10.zip",
    "RiftPulse.Pcvr-0.5.0.zip",
    "RiftPulse.Pcvr-0.6.6.zip",
    "RiftPulse-PCVR-0.6.6-Bundle.zip",
    "RiftPulse.Pcvr-Core-0.6.6.zip",
    "RiftPulse.Pcvr-Chat-0.6.6.zip",
    "RiftPulse.Pcvr-BSR-0.6.6.zip",
    "RiftPulse.Pcvr-Audio-0.6.6.zip",    "RiftPulse.Pcvr-0.6.3.zip",
    "RiftPulse-PCVR-0.6.3-Bundle.zip",
    "RiftPulse.Pcvr-Core-0.6.3.zip",
    "RiftPulse.Pcvr-Chat-0.6.3.zip",
    "RiftPulse.Pcvr-BSR-0.6.3.zip",
    "RiftPulse.Pcvr-Audio-0.6.3.zip",    "RiftPulse.Pcvr-0.6.0.zip",
    "RiftPulse-PCVR-0.6.0-Bundle.zip",
    "RiftPulse-Quest-1.40.8-Modular-0.6.6.zip",
    "RiftPulse-Quest-1.45.3-Modular-0.6.6.zip",
    "RiftPulse-Quest-1.40.8-Core-0.6.6.qmod",
    "RiftPulse-Quest-1.40.8-CHAT-0.6.6.qmod",
    "RiftPulse-Quest-1.40.8-BSR-0.6.6.qmod",
    "RiftPulse-Quest-1.40.8-AUDIO-0.6.6.qmod",
    "RiftPulse-Quest-1.45.3-Core-0.6.6.qmod",
    "RiftPulse-Quest-1.45.3-CHAT-0.6.6.qmod",
    "RiftPulse-Quest-1.45.3-BSR-0.6.6.qmod",
    "RiftPulse-Quest-1.45.3-AUDIO-0.6.6.qmod",    "RiftPulse-Quest-1.40.8-Modular-0.6.0.zip",
    "RiftPulse-Quest-1.45.3-Modular-0.6.0.zip",
    "RiftPulse-Quest-1.40.8-0.6.0-Bundle.zip",
    "RiftPulse-Quest-1.45.3-0.6.0-Bundle.zip",
    "RiftPulse-Quest-1.40.8-Core-0.6.0.qmod",
    "RiftPulse-Quest-1.40.8-CHAT-0.6.0.qmod",
    "RiftPulse-Quest-Core-1.40.8-0.6.0.qmod",
    "RiftPulse-Modular-0.7.0-All-Versions.zip",
    "RiftPulse-Modular-0.6.0-All-Versions.zip",
    "RiftPulse-Quest-1.40.8-0.4.4.qmod",
    "RiftPulse-Quest-1.45.3-0.4.6.qmod",
    "RiftPulse-Quest-1.40.8-0.5.0.qmod",
    "RiftPulse-Quest-1.45.3-0.5.0.qmod",
    "RiftPulse.Pcvr.zip",
    "RiftPulse.Pcvr.dll",
    "RiftPulse-Quest-1.40.8-0.4.3.qmod",
    "RiftPulse-Quest-1.45.3-0.4.3.qmod",
    "RiftPulse-Quest-1.45.3-0.4.4.qmod",
    "RiftPulse-Quest-1.45.3-0.4.5.qmod",
    "RiftPulse.Quest.qmod",
    "RiftPulse-Quest-1.40.8-0.3.49-Alpha.qmod",
    "RiftPulse-Quest-0.3.46-Alpha.qmod",
  ];

  for (const filename of filenames) {
    const response = await worker.fetch(
      new Request("https://riftpulse.test/downloads/" + filename),
      bindings,
    );
    assert.equal(response.status, 200, filename);
    assert.equal(response.headers.get("content-type"), "application/octet-stream", filename);
    assert.equal(
      response.headers.get("content-disposition"),
      "attachment; filename=\"" + filename + "\"",
      filename,
    );
    assert.equal(response.headers.get("x-content-type-options"), "nosniff", filename);
    assert.equal(await response.text(), payload, filename);
  }

  assert.deepEqual(requestedPaths, filenames.map(filename => "/downloads/" + filename));
});
test("developer email Login creates a signed session for an allowlisted email only", async () => {
  const bindings: Env = {
    ...env(),
    DEVELOPER_EMAILS: "DevOne@example.com, Other.User@example.com",
    BETTER_AUTH_SECRET: "unit-test-developer-session-secret-with-32-bytes-minimum",
    APP_BASE_URL: "https://riftpulse.test",
    TRUSTED_ORIGINS: "https://riftpulse.test",
  };

  const approved = await call("/api/v1/developer-access/login", {
    method: "POST",
    headers: { origin: "https://riftpulse.test", "content-type": "application/json" },
    body: JSON.stringify({ email: "  DEVONE@EXAMPLE.COM " }),
  }, bindings);
  assert.equal(approved.status, 200, await approved.clone().text());
  assert.deepEqual(await approved.json(), { authorized: true, email: "devone@example.com" });
  const setCookie = approved.headers.get("set-cookie");
  assert.ok(setCookie);
  assert.match(setCookie, /HttpOnly/);
  assert.match(setCookie, /Secure/);
  assert.match(setCookie, /SameSite=Lax/);
  assert.ok(bindings.DB.users.has("devone@example.com"));
  assert.equal(bindings.DB.users.get("devone@example.com")?.id, [...bindings.DB.developerAccounts.keys()][0]);

  const cookie = setCookie.split(";")[0];
  const access = await call("/api/v1/developer-access", { headers: { cookie } }, bindings);
  assert.equal(access.status, 200);
  assert.deepEqual(await access.json(), { authorized: true, email: "devone@example.com" });

  const page = await call("/developer-access", { headers: { cookie } }, bindings);
  assert.equal(page.status, 302);
  assert.equal(page.headers.get("location"), "https://riftpulse.test/developer-dashboard");

  const protectedApi = await call("/api/v1/song-requests", { headers: { cookie } }, bindings);
  assert.equal(protectedApi.status, 200, await protectedApi.clone().text());
  assert.deepEqual((await protectedApi.json()).requests, []);

  const denied = await call("/api/v1/developer-access/login", {
    method: "POST",
    headers: { origin: "https://riftpulse.test", "content-type": "application/json" },
    body: JSON.stringify({ email: "not-approved@example.com" }),
  }, bindings);
  assert.equal(denied.status, 403);
  assert.equal((await denied.json()).error.code, "developer_access_required");
  assert.equal(denied.headers.get("set-cookie"), null);

  const invalid = await call("/api/v1/developer-access/login", {
    method: "POST",
    headers: { origin: "https://riftpulse.test", "content-type": "application/json" },
    body: JSON.stringify({ email: "not-an-email" }),
  }, bindings);
  assert.equal(invalid.status, 400);
  assert.equal((await invalid.json()).error.code, "validation_failed");

  const [cookieName, cookieToken] = cookie.split("=");
  const [sessionPayload, sessionSignature] = cookieToken.split(".");
  const changedSignature = (sessionSignature.startsWith("a") ? "b" : "a") + sessionSignature.slice(1);
  const tamperedCookie = cookieName + "=" + sessionPayload + "." + changedSignature;
  const tampered = await call("/api/v1/developer-access", { headers: { cookie: tamperedCookie } }, bindings);
  assert.equal(tampered.status, 401);

  const logout = await call("/api/v1/developer-access/logout", {
    method: "POST", headers: { origin: "https://riftpulse.test" },
  }, bindings);
  assert.equal(logout.status, 200);
  assert.match(logout.headers.get("set-cookie") ?? "", /Max-Age=0/);
});

test("developer access page uses the email as the username and contains no Google sign-in UI", async () => {
  const response = await call("/developer-access", {}, {
    ...env(),
    DEVELOPER_EMAILS: "developer@example.com",
  });
  assert.equal(response.status, 200);
  const page = await response.text();
  assert.match(page, /id="developer-email"/);
  assert.match(page, /id="login-button"/);
  assert.match(page, /api\/v1\/developer-access\/login/);
  assert.doesNotMatch(page, /Google|google|sign-in\/social/);
});

test("Google social sign-in is removed from the developer auth endpoints", async () => {
  const response = await call("/api/auth/sign-in/social", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ provider: "google" }),
  }, { ...env(), DEVELOPER_EMAILS: "developer@example.com" });
  assert.equal(response.status, 404);
  assert.equal((await response.json()).error.code, "google_signin_removed");
});

test("public signup has an explicit feature gate and is not mislabeled as an origin failure", async () => {
  const baseBindings: Env = {
    ...env(),
    DEVELOPER_EMAILS: "developer@example.com",
    APP_BASE_URL: "https://app.riftpulse.me",
    TRUSTED_ORIGINS: "https://app.riftpulse.me",
  };
  const request: RequestInit = {
    method: "POST",
    headers: { origin: "https://app.riftpulse.me", "content-type": "application/json" },
    body: JSON.stringify({ name: "Invalid Test", email: "not-an-email", password: "short" }),
  };

  const closed = await call("/api/auth/sign-up/email", request, baseBindings);
  assert.equal(closed.status, 403);
  assert.equal((await closed.json()).error.code, "public_signup_disabled");

  const opened = await call("/api/auth/sign-up/email", request, {
    ...baseBindings,
    PUBLIC_SIGNUP_ENABLED: "true",
  });
  // The auth backend is intentionally absent in this guard-only test. Reaching
  // auth_not_configured proves the preview layer no longer rejects public sign-up.
  assert.equal(opened.status, 503);
  assert.equal((await opened.json()).error.code, "auth_not_configured");
});

test("health and version routes stay public when developer allowlisting is enabled", async () => {
  const bindings: Env = { ...env(), DEVELOPER_EMAILS: "developer@example.com" };
  const health = await call("/api/v1/health", {}, bindings);
  assert.equal(health.status, 200);
  assert.equal((await health.json()).apiVersion, "v1");
  const version = await call("/api/v1/version", {}, bindings);
  assert.deepEqual((await version.json()).modules, ["chat", "bsr-song-request", "tts-sound-alerts"]);
});

test("onboarding preferences are account-authenticated", async () => {
  const listing = await call("/api/v1/onboarding");
  assert.equal(listing.status, 503);
  assert.equal((await listing.json()).error.code, "auth_not_configured");

  const save = await call("/api/v1/onboarding", {
    method: "POST",
    headers: { origin: "https://riftpulse.test", "content-type": "application/json" },
    body: JSON.stringify({ completed: true }),
  });
  assert.equal(save.status, 503);
  assert.equal((await save.json()).error.code, "auth_not_configured");
});

test("release update history and read-state routes require an authenticated account", async () => {
  const listing = await call("/api/v1/updates");
  assert.equal(listing.status, 503);
  assert.equal((await listing.json()).error.code, "auth_not_configured");

  const marking = await call("/api/v1/updates/read", {
    method: "POST",
    headers: { origin: "https://riftpulse.test" },
  });
  assert.equal(marking.status, 503);
  assert.equal((await marking.json()).error.code, "auth_not_configured");
});

test("redirects insecure RiftPulse browser origins to HTTPS before auth or asset handling", async () => {
  const response = await worker.fetch(new Request("http://app.riftpulse.me/api/auth/sign-in/email?next=%2F"), env());
  assert.equal(response.status, 308);
  assert.equal(response.headers.get("location"), "https://app.riftpulse.me/api/auth/sign-in/email?next=%2F");

  const aliasResponse = await worker.fetch(new Request("http://riftpulse.me/"), env());
  assert.equal(aliasResponse.status, 308);
  assert.equal(aliasResponse.headers.get("location"), "https://riftpulse.me/");
});

test("Railway API proxy preserves OAuth callback redirects for the browser", async () => {
  const bindings: Env = { ...env(), RAILWAY_API_URL: "https://riftpulse-api.test" };
  const originalFetch = globalThis.fetch;
  let observedRedirect: RequestRedirect | null = null;
  const expectedLocation = "https://app.riftpulse.me/?provider=twitch&status=connected";

  globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
    const upstreamRequest = input instanceof Request ? input : new Request(input, init);
    observedRedirect = upstreamRequest.redirect;
    assert.equal(upstreamRequest.url, "https://riftpulse-api.test/api/v1/providers/twitch/callback?code=example");
    return new Response(null, { status: 303, headers: { location: expectedLocation } });
  };

  try {
    const response = await worker.fetch(new Request(
      "https://app.riftpulse.me/api/v1/providers/twitch/callback?code=example",
    ), bindings);
    assert.equal(observedRedirect, "manual");
    assert.equal(response.status, 303);
    assert.equal(response.headers.get("location"), expectedLocation);
    assert.equal(response.headers.get("set-cookie"), null, "the rewritten Twitch flow does not depend on a browser state cookie");
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("Twitch homepage OAuth response is forwarded to the server callback before the SPA loads", async () => {
  const bindings: Env = { ...env(), RAILWAY_API_URL: "https://riftpulse-api.test" };
  const originalFetch = globalThis.fetch;
  const expectedLocation = "https://app.riftpulse.me/?provider=twitch&status=connected";
  let observedUrl = "";

  globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
    const upstreamRequest = input instanceof Request ? input : new Request(input, init);
    observedUrl = upstreamRequest.url;
    assert.equal(upstreamRequest.method, "GET");
    assert.equal(upstreamRequest.redirect, "manual");
    return new Response(null, { status: 303, headers: { location: expectedLocation } });
  };

  try {
    const response = await worker.fetch(new Request(
      "https://app.riftpulse.me/?code=oauth-code&state=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa&scope=user%3Aread%3Achat",
    ), bindings);
    assert.equal(observedUrl, "https://riftpulse-api.test/api/v1/providers/twitch/callback?code=oauth-code&state=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa&scope=user%3Aread%3Achat");
    assert.equal(response.status, 303);
    assert.equal(response.headers.get("location"), expectedLocation);
  } finally {
    globalThis.fetch = originalFetch;
  }
});



test("Railway API proxy preserves the JSON Twitch authorization handoff", async () => {
  const bindings: Env = { ...env(), RAILWAY_API_URL: "https://riftpulse-api.test" };
  const originalFetch = globalThis.fetch;
  let observedRedirect: RequestRedirect | null = null;
  const authorizeUrl = "https://id.twitch.tv/oauth2/authorize?client_id=test&response_type=code";

  globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
    const upstreamRequest = input instanceof Request ? input : new Request(input, init);
    observedRedirect = upstreamRequest.redirect;
    assert.equal(upstreamRequest.method, "POST");
    assert.equal(upstreamRequest.url, "https://riftpulse-api.test/api/v1/providers/twitch/connect");
    assert.equal(upstreamRequest.headers.get("origin"), "https://app.riftpulse.me");
    return new Response(JSON.stringify({ authorizationUrl: authorizeUrl }), {
      headers: { "content-type": "application/json; charset=utf-8" },
    });
  };

  try {
    const response = await worker.fetch(new Request(
      "https://app.riftpulse.me/api/v1/providers/twitch/connect",
      { method: "POST", headers: { origin: "https://app.riftpulse.me" } },
    ), bindings);
    assert.equal(observedRedirect, "manual");
    assert.equal(response.status, 200);
    assert.deepEqual(await response.json(), { authorizationUrl: authorizeUrl });
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test("Quest can register a pairing challenge without a Unity upload handler or URL secrets", async () => {
  const bindings = env();
  const deviceId = "550e8400-e29b-41d4-a716-446655440000";
  const credential = "c".repeat(64);
  const response = await call("/api/v1/pairing/challenges/create", {
    method: "GET",
    headers: {
      "x-rp-pairing-code": "48126",
      "x-rp-device-credential": credential,
      "x-rp-device-id": deviceId,
      "x-rp-platform": "quest",
      "x-rp-game-version": "1.40.8_7379",
      "x-rp-mod-version": "0.1.20",
    },
  }, bindings);
  assert.equal(response.status, 201, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.status, "pending");
  assert.equal(typeof payload.challengeId, "string");
  assert.equal("code" in payload, false);
  assert.equal("deviceCredential" in payload, false);
  const saved = bindings.DB.challenges.get(payload.challengeId);
  assert.ok(saved);
  assert.equal(saved.device_id, deviceId);
  assert.notEqual(saved.code_digest, "48126");
  assert.notEqual(saved.device_credential_digest, credential);
});

test("Quest pairing header route rejects missing or malformed secure headers", async () => {
  const response = await call("/api/v1/pairing/challenges/create", {
    method: "GET",
    headers: { "x-rp-pairing-code": "12x45" },
  });
  assert.equal(response.status, 400);
});

test("Quest can save a module toggle with a device-authenticated header request", async () => {
  const bindings = env();
  const credential = "d".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  const response = await call("/api/v1/device/settings/modules/chat", {
    method: "GET",
    headers: {
      authorization: "Bearer " + credential,
      "x-riftpulse-enabled": "false",
    },
  }, bindings);
  assert.equal(response.status, 200, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.moduleKey, "chat");
  assert.equal(payload.enabled, false);
  assert.equal(bindings.DB.moduleSettings.get("chat")?.enabled, 0);
});

test("native chat panel feed requires device auth and reports chat toggle plus viewer summary", async () => {
  const denied = await call("/api/v1/device/chat/panel");
  assert.equal(denied.status, 401);

  const bindings = env();
  const credential = "b".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  const response = await call("/api/v1/device/chat/panel", {
    headers: { authorization: "Bearer " + credential },
  }, bindings);
  assert.equal(response.status, 200, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.chatEnabled, true);
  assert.equal(typeof payload.sessionStartedAt, "string");
  assert.equal(new Date(payload.sessionStartedAt).toISOString(), payload.sessionStartedAt);
  assert.equal(bindings.DB.lastPanelBindings[1], payload.sessionStartedAt, "the server-issued timestamp must be the SQL cutoff");
  assert.equal(bindings.DB.lastPanelBindings[3], payload.sessionStartedAt, "chat and events must share the session cutoff");
  assert.match(bindings.DB.lastPanelQuery, /received_at >= \?/);
  assert.deepEqual(payload.messages, []);
  assert.deepEqual(payload.viewers, {
    total: null,
    includedProviders: [],
    missingProviders: ["twitch", "youtube", "tiktok"],
    partial: false,
  });
});

test("native chat panel feed matches the newest Events/Chat records", async () => {
  const bindings = env();
  const credential = "9".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  bindings.DB.panelFeed.push(
    {
      id: "twitch:chat-1", provider: "twitch", channelName: "Streamer",
      senderName: "ViewerOne", text: "Hello from Twitch chat", receivedAt: "2026-11-14T20:00:00.000Z", badgesJson: JSON.stringify({ moderator: true }),
    },
    {
      id: "youtube:event-1", provider: "youtube", channelName: "Streamer",
      senderName: "ViewerTwo", text: "sent a Super Chat", receivedAt: "2026-11-14T20:00:01.000Z", eventKind: "super_chat", badgesJson: "{}",
    },
  );
  const response = await call("/api/v1/device/chat/panel", {
    headers: { authorization: "Bearer " + credential },
  }, bindings);
  assert.equal(response.status, 200, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.chatEnabled, true);
  assert.equal(payload.messages.length, 2);
  assert.equal(payload.messages[0].text, "Hello from Twitch chat");
  assert.equal(payload.messages[0].displayName, "ViewerOne");
  assert.equal(payload.messages[1].displayName, "ViewerTwo");
  assert.equal(payload.messages[0].eventKind ?? null, null);
  assert.equal(payload.messages[0].moderator, true);
  assert.deepEqual(payload.messages[0].badges, { moderator: true, subscriber: false, verified: false });
  assert.equal(payload.messages[1].moderator, false);
  assert.equal(payload.messages[1].eventKind, "super_chat");
  assert.ok(payload.messages.some((message: { text: string }) => message.text === "Hello from Twitch chat"));
  assert.ok(payload.messages.some((message: { text: string }) => message.text === "sent a Super Chat"));
  assert.deepEqual(payload.viewers, {
    total: null,
    includedProviders: [],
    missingProviders: ["twitch", "youtube", "tiktok"],
    partial: false,
  });
});

test("native chat feed remains available to in-game audio when Chat display is disabled", async () => {
  const bindings = env();
  const credential = "e".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  bindings.DB.moduleSettings.set("chat", { enabled: 0, settings_json: "{}" });
  bindings.DB.moduleSettings.set("tts-sound-alerts", { enabled: 1, settings_json: "{}" });
  bindings.DB.panelFeed.push({
    id: "twitch:audio-only-1", provider: "twitch", channelName: "Streamer",
    senderName: "ViewerOne", text: "Audio-only delivery", receivedAt: "2026-12-11T16:00:00.000Z",
    badgesJson: "{}",
  });

  const response = await call("/api/v1/device/chat/panel", {
    headers: { authorization: "Bearer " + credential },
  }, bindings);
  assert.equal(response.status, 200, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.chatEnabled, false);
  assert.equal(payload.messages.length, 1);
  assert.equal(payload.messages[0].text, "Audio-only delivery");
});
test("Quest managed HTTP JSON PATCH saves a module preference with device authorization", async () => {
  const bindings = env();
  const credential = "f".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  const response = await call("/api/v1/device/settings/modules/chat", {
    method: "PATCH",
    headers: {
      authorization: "Bearer " + credential,
      "content-type": "application/json",
    },
    body: JSON.stringify({ enabled: false }),
  }, bindings);
  assert.equal(response.status, 200, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.moduleKey, "chat");
  assert.equal(payload.enabled, false);
  assert.equal(bindings.DB.moduleSettings.get("chat")?.enabled, 0);
});

test("saving BSR command settings preserves the queue open/closed state", async () => {
  const bindings = env();
  const credential = "f".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  bindings.DB.moduleSettings.set("bsr-song-request", {
    enabled: 1,
    settings_json: JSON.stringify({
      command: "!BSR",
      requesterCooldownSeconds: 30,
      queueLimit: 10,
      queueOpen: false,
    }),
  });

  const response = await call("/api/v1/device/settings/modules/bsr-song-request", {
    method: "PATCH",
    headers: {
      authorization: "Bearer " + credential,
      "content-type": "application/json",
    },
    body: JSON.stringify({
      settings: {
        command: "!DANCE",
        requesterCooldownSeconds: 12,
        queueLimit: 4,
      },
    }),
  }, bindings);

  assert.equal(response.status, 200, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.settings.command, "!DANCE");
  assert.equal(payload.settings.requesterCooldownSeconds, 12);
  assert.equal(payload.settings.queueLimit, 4);
  assert.equal(payload.settings.queueOpen, false);
});

test("Quest module toggle header route rejects unauthenticated or malformed input", async () => {
  const denied = await call("/api/v1/device/settings/modules/chat", {
    method: "GET",
    headers: { "x-riftpulse-enabled": "true" },
  });
  assert.equal(denied.status, 401);
  const bindings = env();
  const credential = "e".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  const malformed = await call("/api/v1/device/settings/modules/chat", {
    method: "GET",
    headers: { authorization: "Bearer " + credential, "x-riftpulse-enabled": "maybe" },
  }, bindings);
  assert.equal(malformed.status, 400);
});

test("pairing challenge stores a digest and never returns the raw code", async () => {
  const bindings = env();
  const response = await call("/api/v1/pairing/challenges", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({
      code: "04271",
      deviceCredential: "a".repeat(64),
      deviceId: "550e8400-e29b-41d4-a716-446655440000",
      platform: "quest",
      gameVersion: "1.40.8_7379",
      modVersion: "0.1.0-dev",
    }),
  }, bindings);
  assert.equal(response.status, 201);
  const payload = await response.json() as Record<string, unknown>;
  assert.equal(payload.status, "pending");
  assert.equal(typeof payload.challengeId, "string");
  assert.equal("code" in payload, false);
  const saved = bindings.DB.challenges.get(payload.challengeId as string);
  assert.ok(saved);
  assert.notEqual(saved.code_digest, "04271");
  assert.match(saved.code_digest ?? "", /^[0-9a-f]{64}$/);
  assert.match(saved.device_credential_digest ?? "", /^[0-9a-f]{64}$/);
  assert.notEqual(saved.device_credential_digest, "a".repeat(64));
  assert.equal("deviceCredential" in payload, false);

  const statusResponse = await call(`/api/v1/pairing/challenges/${payload.challengeId}`, {}, bindings);
  assert.equal(statusResponse.status, 200);
  assert.equal((await statusResponse.json()).status, "pending");
});

test("Quest can resume pending and claimed pairing sessions after a restart", async () => {
  const bindings = env();
  const deviceId = "550e8400-e29b-41d4-a716-446655440000";
  const credential = "a".repeat(64);
  const digestBytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  const credentialDigest = Array.from(new Uint8Array(digestBytes), byte => byte.toString(16).padStart(2, "0")).join("");

  const created = await call("/api/v1/pairing/challenges", {
    method: "POST", headers: { "content-type": "application/json" },
    body: JSON.stringify({
      code: "48261", deviceCredential: credential, deviceId, platform: "quest",
      gameVersion: "1.40.8_7379", modVersion: "0.1.25",
    }),
  }, bindings);
  assert.equal(created.status, 201);
  const createdPayload = await created.json() as { challengeId: string };

  const resumeBody = JSON.stringify({ deviceId, deviceCredential: credential });
  const pending = await call("/api/v1/pairing/resume", {
    method: "POST", headers: { "content-type": "application/json" }, body: resumeBody,
  }, bindings);
  assert.equal(pending.status, 200, await pending.clone().text());
  assert.deepEqual(await pending.json(), {
    challengeId: createdPayload.challengeId,
    status: "pending",
    expiresAt: bindings.DB.challenges.get(createdPayload.challengeId)?.expires_at,
    pollAfterMs: 1500,
  });

  const saved = bindings.DB.challenges.get(createdPayload.challengeId)!;
  saved.status = "claimed";
  saved.device_credential_digest = null;
  saved.claimed_at = new Date().toISOString();
  bindings.DB.deviceCredentialDigest = credentialDigest;
  const claimed = await call("/api/v1/pairing/resume", {
    method: "POST", headers: { "content-type": "application/json" }, body: resumeBody,
  }, bindings);
  assert.equal(claimed.status, 200, await claimed.clone().text());
  assert.equal((await claimed.json()).status, "claimed");

  const nextCreated = await call("/api/v1/pairing/challenges", {
    method: "POST", headers: { "content-type": "application/json" },
    body: JSON.stringify({
      code: "48262", deviceCredential: credential, deviceId, platform: "quest",
      gameVersion: "1.40.8_7379", modVersion: "0.1.25",
    }),
  }, bindings);
  assert.equal(nextCreated.status, 201);
  const nextPayload = await nextCreated.json() as { challengeId: string };
  const latest = await call("/api/v1/pairing/resume", {
    method: "POST", headers: { "content-type": "application/json" }, body: resumeBody,
  }, bindings);
  assert.equal(latest.status, 200);
  const latestPayload = await latest.json();
  assert.equal(latestPayload.status, "pending");
  assert.equal(latestPayload.challengeId, nextPayload.challengeId);

  const denied = await call("/api/v1/pairing/resume", {
    method: "POST", headers: { "content-type": "application/json" },
    body: JSON.stringify({ deviceId, deviceCredential: "f".repeat(64) }),
  }, bindings);
  assert.equal(denied.status, 404);
});

test("rejects an active code collision and caps active challenges per device", async () => {
  const bindings = env();
  const baseBody = {
    code: "10001",
    deviceCredential: "b".repeat(64),
    deviceId: "550e8400-e29b-41d4-a716-446655440000",
    platform: "quest",
    gameVersion: "1.40.8_7379",
    modVersion: "0.1.0-dev",
  };
  const first = await call("/api/v1/pairing/challenges", {
    method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify(baseBody),
  }, bindings);
  assert.equal(first.status, 201);

  const collision = await call("/api/v1/pairing/challenges", {
    method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify(baseBody),
  }, bindings);
  assert.equal(collision.status, 409);

  for (const code of ["10002", "10003"]) {
    const response = await call("/api/v1/pairing/challenges", {
      method: "POST", headers: { "content-type": "application/json" },
      body: JSON.stringify({ ...baseBody, code }),
    }, bindings);
    assert.equal(response.status, 201);
  }
  const limited = await call("/api/v1/pairing/challenges", {
    method: "POST", headers: { "content-type": "application/json" },
    body: JSON.stringify({ ...baseBody, code: "10004" }),
  }, bindings);
  assert.equal(limited.status, 429);
});

test("rejects invalid pairing code and fails closed when auth is not configured", async () => {
  const invalid = await call("/api/v1/pairing/challenges", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({
      code: "12x45",
      deviceId: "550e8400-e29b-41d4-a716-446655440000",
      platform: "quest",
      gameVersion: "1.40.8_7379",
      modVersion: "0.1.0-dev",
    }),
  });
  assert.equal(invalid.status, 400);
  const claim = await call("/api/v1/pairing/claim", {
    method: "POST",
    headers: { "content-type": "application/json", origin: "https://riftpulse.test" },
    body: JSON.stringify({ code: "04271" }),
  }, { ...env(), APP_BASE_URL: "https://riftpulse.test", TRUSTED_ORIGINS: "https://riftpulse.test" });
  assert.equal(claim.status, 503);
});

test("YouTube live-chat polling fails closed when authentication is not configured", async () => {
  const response = await call("/api/v1/providers/youtube/poll", {
    method: "POST", headers: { "content-type": "application/json", origin: "https://riftpulse.test" }, body: "{}",
  }, { ...env(), APP_BASE_URL: "https://riftpulse.test", TRUSTED_ORIGINS: "https://riftpulse.test" });
  assert.equal(response.status, 503);
  const payload = await response.json();
  assert.equal(payload.error.code, "auth_not_configured");
});

test("requires pairing configuration and rejects unknown API routes", async () => {
  const unconfigured = await call("/api/v1/pairing/challenges", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ code: "04271" }),
  }, { DB: new FakeD1() });
  assert.equal(unconfigured.status, 503);
  const missing = await call("/api/v1/not-a-route");
  assert.equal(missing.status, 404);
});


test("private TikTok account discovery requires the bridge secret", async () => {
  const secret = "unit-test-connector-secret-that-is-at-least-32-bytes";
  const bindings = { ...env(), TIKTOK_CONNECTOR_INGEST_SECRET: secret };
  const denied = await call("/api/v1/internal/tiktok/accounts", {}, bindings);
  assert.equal(denied.status, 401);
  const allowed = await call("/api/v1/internal/tiktok/accounts", {
    headers: { authorization: "Bearer " + secret },
  }, bindings);
  assert.equal(allowed.status, 200);
  assert.deepEqual((await allowed.json()).accounts, []);
});


test("private TikTok connection status route requires the bridge secret", async () => {
  const secret = "unit-test-connector-secret-that-is-at-least-32-bytes";
  const bindings = { ...env(), TIKTOK_CONNECTOR_INGEST_SECRET: secret };
  const denied = await call("/api/v1/internal/tiktok/status", {
    method: "POST", headers: { "content-type": "application/json" },
    body: JSON.stringify({ accountId: "acct", username: "creator", status: "connected" }),
  }, bindings);
  assert.equal(denied.status, 401);
});

test("in-game chat feed requires a valid paired-device credential", async () => {
  const bindings = env();
  const credential = "a".repeat(64);
  const digestBytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digestBytes), byte => byte.toString(16).padStart(2, "0")).join("");

  const denied = await call("/api/v1/device/chat/messages", {}, bindings);
  assert.equal(denied.status, 401);
  assert.equal((await denied.json()).error.code, "device_authentication_required");

  const response = await call("/api/v1/device/chat/messages", {
    headers: { authorization: "Bearer " + credential },
  }, bindings);
  assert.equal(response.status, 200);
  assert.deepEqual((await response.json()).messages, []);
});

test("paired devices can read the active BSR queue only with a valid device credential", async () => {
  const denied = await call("/api/v1/device/song-requests");
  assert.equal(denied.status, 401);

  const bindings = env();
  const credential = "c".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  bindings.DB.songRequestRows.push({
    id: "550e8400-e29b-41d4-a716-446655440000", provider: "twitch", requesterName: "ViewerOne",
    beatsaverKey: "abc123", songName: "Example Song", status: "queued",
    resultCode: null, createdAt: "2026-11-17T15:00:00.000Z",
  });

  bindings.DB.songRequestRows.push({
    id: "550e8400-e29b-41d4-a716-446655440001", provider: "tiktok", requesterName: "ViewerTwo",
    beatsaverKey: null, songName: null, status: "rejected",
    resultCode: "invalid_map_id", createdAt: "2026-11-17T15:01:00.000Z",
  });
  const response = await call("/api/v1/device/song-requests", {
    headers: { authorization: "Bearer " + credential },
  }, bindings);
  assert.equal(response.status, 200, await response.clone().text());
  const payload = await response.json();
  assert.equal(payload.enabled, true);
  assert.equal(payload.requests.length, 1);
  assert.equal(payload.requests[0].beatsaverKey, "abc123");
  assert.equal(payload.requests[0].songName, "Example Song");
  assert.equal(payload.history.length, 1);
  assert.equal(payload.history[0].resultCode, "invalid_map_id");
  assert.equal(payload.history[0].beatsaverKey, null);
  assert.equal(payload.settings.command, "!BSR");
  assert.equal(payload.settings.requesterCooldownSeconds, 30);
  assert.equal(payload.settings.queueLimit, 10);

  const update = await call("/api/v1/device/song-requests/550e8400-e29b-41d4-a716-446655440000", {
    method: "PATCH",
    headers: { authorization: "Bearer " + credential, "content-type": "application/json" },
    body: JSON.stringify({ status: "downloaded" }),
  }, bindings);
  assert.equal(update.status, 200, await update.clone().text());
  assert.equal((await update.json()).request.status, "downloaded");
});

test("paired devices can retrieve a BeatSaver archive through the authenticated download relay", async () => {
  const bindings = env();
  const credential = "e".repeat(64);
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
  bindings.DB.deviceCredentialDigest = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
  const requestId = "550e8400-e29b-41d4-a716-446655440000";
  bindings.DB.songRequestRows.push({
    id: requestId, provider: "twitch", requesterName: "ViewerOne",
    beatsaverKey: "abc123", songName: "Example Song", status: "queued",
    resultCode: null, createdAt: "2026-11-17T15:00:00.000Z",
  });

  const originalFetch = globalThis.fetch;
  const archiveBytes = new Uint8Array(128).fill(7);
  globalThis.fetch = async (input: RequestInfo | URL): Promise<Response> => {
    const url = input instanceof Request ? input.url : String(input);
    if (url === "https://api.beatsaver.com/maps/id/abc123") {
      return new Response(JSON.stringify({
        versions: [{ state: "Published", downloadURL: "https://cdn.beatsaver.com/example.zip" }],
      }), { headers: { "content-type": "application/json" } });
    }
    if (url === "https://cdn.beatsaver.com/example.zip") {
      return new Response(archiveBytes, { headers: { "content-type": "application/zip" } });
    }
    throw new Error("Unexpected external request: " + url);
  };

  try {
    const path = "/api/v1/device/song-requests/" + requestId + "/archive";
    const denied = await call(path);
    assert.equal(denied.status, 401);

    const response = await call(path, {
      headers: { authorization: "Bearer " + credential },
    }, bindings);
    assert.equal(response.status, 200, await response.clone().text());
    const payload = await response.json();
    assert.equal(payload.beatsaverKey, "abc123");
    assert.equal(payload.songName, "Example Song");
    assert.equal(payload.archiveBytes, archiveBytes.byteLength);
    assert.equal(atob(payload.archiveBase64), String.fromCharCode(...archiveBytes));
  } finally {
    globalThis.fetch = originalFetch;
  }
});
test("browser BSR queue routes fail closed when account authentication is not configured", async () => {
  const listing = await call("/api/v1/song-requests");
  assert.equal(listing.status, 503);
  assert.equal((await listing.json()).error.code, "auth_not_configured");

  const update = await call("/api/v1/song-requests/550e8400-e29b-41d4-a716-446655440000", {
    method: "PATCH",
    headers: { origin: "https://riftpulse.test", "content-type": "application/json" },
    body: JSON.stringify({ status: "played" }),
  });
  assert.equal(update.status, 503);
  assert.equal((await update.json()).error.code, "auth_not_configured");
});
test("daily wheel state and spin routes require an authenticated account", async () => {
  const listing = await call("/api/v1/daily-wheel");
  assert.equal(listing.status, 503);
  assert.equal((await listing.json()).error.code, "auth_not_configured");

  const spin = await call("/api/v1/daily-wheel", {
    method: "POST",
    headers: { origin: "https://riftpulse.test", "content-type": "application/json" },
    body: "{}",
  });
  assert.equal(spin.status, 503);
  assert.equal((await spin.json()).error.code, "auth_not_configured");
});


test("daily wheel weighted prize rolls match the exact requested odds", () => {
  const counts = { none: 0, tts_24h: 0, premium_monthly: 0, premium_yearly: 0 };
  for (let roll = 0; roll < DAILY_WHEEL_ROLL_RANGE; roll++) counts[selectDailyWheelPrize(roll)]++;
  assert.equal(counts.premium_yearly, 1);
  assert.equal(counts.premium_monthly, 370);
  assert.equal(counts.tts_24h, 18_500);
  assert.equal(counts.none, 351_129);
  assert.equal(counts.premium_monthly / DAILY_WHEEL_ROLL_RANGE, 1 / 1_000);
  assert.equal(counts.tts_24h / DAILY_WHEEL_ROLL_RANGE, 1 / 20);
  assert.equal(counts.premium_yearly / DAILY_WHEEL_ROLL_RANGE, 1 / 370_000);
  assert.throws(() => selectDailyWheelPrize(-1), RangeError);
  assert.throws(() => selectDailyWheelPrize(DAILY_WHEEL_ROLL_RANGE), RangeError);
});

test("daily wheel Paddle coupons are free, one-use, and restricted to the winning price", () => {
  const payload = buildDailyWheelDiscountPayload({
    accountId: "account-1",
    prizeKey: "premium_yearly",
    prizeLabel: "Premium Yearly",
    priceId: "pri_yearly",
    spunAt: 1_800_000_000_000,
  });
  assert.equal(payload.enabled_for_checkout, true);
  assert.equal(payload.mode, "standard");
  assert.equal(payload.type, "percentage");
  assert.equal(payload.amount, "100");
  assert.equal(payload.recur, false);
  assert.equal(payload.usage_limit, 1);
  assert.deepEqual(payload.restrict_to, ["pri_yearly"]);
  assert.equal(payload.code, undefined, "Paddle should generate the code");
  assert.deepEqual(payload.custom_data, {
    riftpulse_account_id: "account-1",
    riftpulse_wheel_prize: "premium_yearly",
    riftpulse_wheel_spun_at: 1_800_000_000_000,
  });

  const parsed = parseDailyWheelDiscountResponse({
    data: {
      id: "dsc_01234567890123456789012345",
      status: "active",
      code: "RPWINNER25",
      enabled_for_checkout: true,
      mode: "standard",
      type: "percentage",
      amount: "100",
      recur: false,
      usage_limit: 1,
      restrict_to: ["pri_yearly"],
    },
  }, "pri_yearly");
  assert.deepEqual(parsed, { id: "dsc_01234567890123456789012345", code: "RPWINNER25" });
  assert.equal(parseDailyWheelDiscountResponse({ data: { id: "dsc_bad", code: "bad" } }, "pri_yearly"), null);
});
