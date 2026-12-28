import { createServer } from "node:http";
import { createHash, timingSafeEqual } from "node:crypto";
import { createAuth } from "../../src/auth.ts";
import worker from "../../src/index.ts";
import { getDeveloperSession } from "../../src/developer-session.ts";
import { WebSocketServer } from "ws";
import { startTikTokEulerConnector } from "./tiktok-euler.mjs";

const PORT = Number(process.env.PORT || 3000);
const JSON_HEADERS = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" };

class RemoteD1Statement {
  constructor(db, sql, params = []) { this.db = db; this.sql = sql; this.params = params; }
  bind(...params) { return new RemoteD1Statement(this.db, this.sql, params); }
  async all() { return this.db.query(this.sql, this.params); }
  async run() { return this.db.query(this.sql, this.params); }
  async first(columnName) {
    const result = await this.all();
    const row = result.results?.[0] ?? null;
    return row && columnName ? row[columnName] ?? null : row;
  }
}
class RemoteD1Database {
  constructor() {
    this.accountId = process.env.CLOUDFLARE_ACCOUNT_ID;
    this.databaseId = process.env.CLOUDFLARE_D1_DATABASE_ID;
    this.token = process.env.CLOUDFLARE_API_TOKEN;
  }
  prepare(sql) { return new RemoteD1Statement(this, sql); }
  async exec(sql) {
    const result = await this.query(sql, []);
    if (!result.success) throw new Error(result.error || "Cloudflare D1 exec failed.");
    return { count: result.meta?.changes ?? 0, duration: result.meta?.duration ?? 0 };
  }
  async query(sql, params = []) {
    if (!this.accountId || !this.databaseId || !this.token) {
      return { success: false, results: [], error: "Cloudflare D1 access is not configured." };
    }
    const response = await fetch(`https://api.cloudflare.com/client/v4/accounts/${this.accountId}/d1/database/${this.databaseId}/query`, {
      method: "POST",
      headers: { authorization: `Bearer ${this.token}`, "content-type": "application/json" },
      body: JSON.stringify({ sql, params }),
    });
    const payload = await response.json().catch(() => null);
    const result = Array.isArray(payload?.result) ? payload.result[0] : null;
    if (!response.ok || payload?.success !== true || result?.success === false) {
      const error = String(payload?.errors?.[0]?.message || result?.error || `D1 query failed (${response.status}).`);
      // Log only a coarse SQL operation/table signature: never statement text or bound values.
      const normalizedSql = sql.trim().replace(/\\s+/g, " ");
      const operation = normalizedSql.match(/^(SELECT|INSERT|UPDATE|DELETE|REPLACE|PRAGMA|WITH|CREATE|ALTER|DROP|BEGIN|COMMIT|ROLLBACK)\\b/i)?.[1]?.toUpperCase() ?? "OTHER";
      const table = normalizedSql.match(/\\b(?:FROM|INTO|UPDATE|JOIN|TABLE)\\s+["`]?([A-Za-z_][A-Za-z0-9_]*)/i)?.[1] ?? "unknown";
      const shape = normalizedSql.replace(/'(?:''|[^'])*'/g, "'?'").slice(0, 180);
      console.error("cloudflare_d1_query_failed", JSON.stringify({ httpStatus: response.status, operation, table, shape, error: error.slice(0, 220) }));
      return { success: false, results: [], error };
    }
    return { success: true, results: result?.results ?? [], meta: result?.meta ?? {} };
  }
  async batch(statements) {
    const results = [];
    for (const statement of statements) {
      const result = await this.query(statement.sql, statement.params);
      results.push(result);
      if (!result.success) break;
    }
    return results;
  }
}

const db = new RemoteD1Database();
const socketsByAccount = new Map();
const chatRoom = {
  idFromName: (name) => String(name),
  get: (accountId) => ({
    async fetch(request) {
      const url = new URL(request.url);
      if (url.pathname !== "/publish" || request.method !== "POST") return new Response("Not found", { status: 404 });
      let payload;
      try { payload = await request.json(); } catch { return new Response("Invalid JSON", { status: 400 }); }
      const sockets = socketsByAccount.get(String(accountId)) ?? new Set();
      const encoded = JSON.stringify(payload);
      let delivered = 0;
      for (const socket of sockets) {
        if (socket.readyState !== 1) { sockets.delete(socket); continue; }
        try { socket.send(encoded); delivered++; } catch { try { socket.close(); } catch {} }
      }
      return Response.json({ delivered }, { headers: { "cache-control": "no-store" } });
    },
  }),
};

const env = {
  DB: process.env.CLOUDFLARE_API_TOKEN ? db : undefined,
  CHAT_ROOM: chatRoom,
  BETTER_AUTH_SECRET: process.env.BETTER_AUTH_SECRET,
  CF_EMAIL_ACCOUNT_ID: process.env.CF_EMAIL_ACCOUNT_ID,
  CF_EMAIL_API_TOKEN: process.env.CF_EMAIL_API_TOKEN,
  CF_EMAIL_FROM: process.env.CF_EMAIL_FROM,
  RESEND_API_KEY: process.env.RESEND_API_KEY,
  RESEND_FROM_EMAIL: process.env.RESEND_FROM_EMAIL,
  PAIRING_HMAC_KEY: process.env.PAIRING_HMAC_KEY,
  TOKEN_ENCRYPTION_KEY: process.env.TOKEN_ENCRYPTION_KEY,
  TIKTOK_CONNECTOR_INGEST_SECRET: process.env.TIKTOK_CONNECTOR_INGEST_SECRET,
  ALLOW_REMOTE_DEV_AUTH: process.env.ALLOW_REMOTE_DEV_AUTH || "false",
  // Keep the existing Railway allowlist intact; this additive variable lets the website add a developer without replacing the base list.
  DEVELOPER_EMAILS: [process.env.DEVELOPER_EMAILS, process.env.DEVELOPER_EMAILS_EXTRA, process.env.DEVELOPER_EMAILS_EXTRA_2].filter(Boolean).join(","),
  DEVELOPER_SESSION_SECRET: process.env.DEVELOPER_SESSION_SECRET,
  APP_BASE_URL: process.env.APP_BASE_URL || "https://app.riftpulse.me",
  TRUSTED_ORIGINS: process.env.TRUSTED_ORIGINS || "https://app.riftpulse.me,https://riftpulse.me",
  PUBLIC_SIGNUP_ENABLED: process.env.PUBLIC_SIGNUP_ENABLED || "false",
  TWITCH_CLIENT_ID: process.env.TWITCH_CLIENT_ID,
  TWITCH_CLIENT_SECRET: process.env.TWITCH_CLIENT_SECRET,
  TWITCH_REDIRECT_URI: process.env.TWITCH_REDIRECT_URI,
  TWITCH_EVENTSUB_SECRET: process.env.TWITCH_EVENTSUB_SECRET,
  YOUTUBE_CLIENT_ID: process.env.YOUTUBE_CLIENT_ID,
  YOUTUBE_CLIENT_SECRET: process.env.YOUTUBE_CLIENT_SECRET,
  YOUTUBE_REDIRECT_URI: process.env.YOUTUBE_REDIRECT_URI,
  KICK_CLIENT_ID: process.env.KICK_CLIENT_ID,
  KICK_CLIENT_SECRET: process.env.KICK_CLIENT_SECRET,
  KICK_REDIRECT_URI: process.env.KICK_REDIRECT_URI,
};

const stopTikTokEulerConnector = startTikTokEulerConnector({ worker, env, capacity:()=>Math.max(0, Math.min(25, Number(process.env.TIKTOK_EULER_MAX_ACCOUNTS)||25) - (stopTikTokEulerConnector.activeCount?.() || 0) - (stopDevConnector?.activeCount?.() || 0)) });
env.TIKTOK_RECONNECT = async (accountId) => typeof stopTikTokEulerConnector.reconnectAccount === "function" ? stopTikTokEulerConnector.reconnectAccount(accountId) : false;


// Private dev bridge: Railway never receives dev browser cookies or device credentials.
const devBridgeSecret = process.env.DEV_RAILWAY_BRIDGE_SECRET?.trim();
const devOrigin = "https://dev.riftpulse.me";
env.V2_VERIFY_DEVELOPER = async discordId => {
 if(!devBridgeSecret||!/^\d{17,20}$/.test(discordId))return false;
 const r=await fetch(devOrigin+"/team/hooks/v2-member",{method:"POST",headers:{"x-riftpulse-dev-bridge":devBridgeSecret,"content-type":"application/json"},body:JSON.stringify({discordId}),redirect:"error",signal:AbortSignal.timeout(5000)});
 if(!r.ok)return false;
 return (await r.json()).allowed===true;
};
const devWorker = { async fetch(request) {
  const path = new URL(request.url).pathname;
  if (!["/api/v1/internal/tiktok/accounts", "/api/v1/internal/tiktok/status", "/api/v1/providers/tiktok/ingest"].includes(path)) return new Response(null, {status: 403});
  const headers = new Headers(request.headers);
  headers.set("x-riftpulse-dev-bridge", devBridgeSecret);
  return fetch(devOrigin + path, {method:request.method,headers, ...(request.method === "GET" ? {} : {body:await request.arrayBuffer()}),redirect:"error",signal:AbortSignal.timeout(15000)});
}};
const stopDevConnector = devBridgeSecret ? startTikTokEulerConnector({worker:devWorker,env:{TIKTOK_CONNECTOR_INGEST_SECRET:devBridgeSecret},maxAccountsOverride:1,capacity:()=>Math.max(0, Math.min(25, Number(process.env.TIKTOK_EULER_MAX_ACCOUNTS)||25) - (stopTikTokEulerConnector.activeCount?.() || 0))}) : null;
function bridgeAuthorized(value) {
  const supplied = Buffer.from(String(value || ""));
  const expected = Buffer.from(devBridgeSecret || "");
  return expected.length >= 32 && supplied.length === expected.length && timingSafeEqual(supplied, expected);
}

const server = createServer(async (req, res) => {
  try {
    const requestUrl = new URL(req.url || "/", `http://${req.headers.host || "localhost"}`);
    const headers = new Headers();
    for (const [name, value] of Object.entries(req.headers)) {
      if (Array.isArray(value)) headers.set(name, value.join(", "));
      else if (value !== undefined) headers.set(name, value);
    }
    if (requestUrl.pathname.startsWith("/internal/riftpulse-dev/")) {
      let status=404, result={ok:false};
      if (!bridgeAuthorized(headers.get("x-riftpulse-dev-bridge"))) status=401;
      else if (requestUrl.pathname === "/internal/riftpulse-dev/health" && req.method === "GET") {
        const check=await devWorker.fetch(new Request("https://riftpulse.internal/api/v1/internal/tiktok/accounts",{headers:{authorization:"Bearer "+devBridgeSecret}}));
        status=check.ok && stopDevConnector?.reconnectAccount ? 200 : 503; result={ok:status===200,dev:true};
      } else if (requestUrl.pathname === "/internal/riftpulse-dev/tiktok/reconnect" && req.method === "POST") {
        const accountId=requestUrl.searchParams.get("accountId");
        if (!accountId || !/^[a-zA-Z0-9_-]{1,128}$/.test(accountId)) status=400;
        else { const accepted=await stopDevConnector?.reconnectAccount?.(accountId); status=accepted?200:409; result={ok:!!accepted}; }
      }
      res.writeHead(status, JSON_HEADERS); return res.end(JSON.stringify(result));
    }
    if (req.method === "OPTIONS") {
      const allowedOrigins = (process.env.TRUSTED_ORIGINS || "https://app.riftpulse.me,https://riftpulse.me")
        .split(",").map(value => value.trim()).filter(Boolean);
      const origin = req.headers.origin;
      const corsHeaders = {
        "access-control-allow-credentials": "true",
        "access-control-allow-methods": "GET,POST,PUT,PATCH,DELETE,OPTIONS",
        "access-control-allow-headers": "content-type,authorization",
        "vary": "Origin",
      };
      if (origin && allowedOrigins.includes(origin)) corsHeaders["access-control-allow-origin"] = origin;
      res.writeHead(204, corsHeaders);
      return res.end();
    }
    const init = { method: req.method, headers };
    if (req.method !== "GET" && req.method !== "HEAD") { init.body = req; init.duplex = "half"; }
    const response = await worker.fetch(new Request(requestUrl, init), env);
    const responseHeaders = new Headers(response.headers);
    const origin = req.headers.origin;
    const trusted = (process.env.TRUSTED_ORIGINS || "https://app.riftpulse.me,https://riftpulse.me").split(",").map(x => x.trim());
    if (origin && trusted.includes(origin)) {
      responseHeaders.set("access-control-allow-origin", origin);
      responseHeaders.set("access-control-allow-credentials", "true");
      responseHeaders.append("vary", "Origin");
    }
    res.writeHead(response.status, Object.fromEntries(responseHeaders.entries()));
    if (req.method === "HEAD" || response.status === 204 || response.status === 304) return res.end();
    res.end(Buffer.from(await response.arrayBuffer()));
  } catch (error) {
    console.error("request_failed", error instanceof Error ? error.message : "unknown");
    if (!res.headersSent) res.writeHead(500, JSON_HEADERS);
    res.end(JSON.stringify({ error: { code: "internal_error", message: "The API could not complete the request." } }));
  }
});

const wss = new WebSocketServer({ noServer: true, maxPayload: 16 * 1024 });
server.on("upgrade", async (req, socket, head) => {
  try {
    const url = new URL(req.url || "/", `http://${req.headers.host || "localhost"}`);
    const origin = req.headers.origin;
    const trusted = (process.env.TRUSTED_ORIGINS || "https://app.riftpulse.me,https://riftpulse.me").split(",").map(x => x.trim());
    if (url.pathname !== "/api/v1/realtime" || !origin || !trusted.includes(origin)) return socket.destroy();
    const headers = new Headers();
    for (const [name, value] of Object.entries(req.headers)) {
      if (Array.isArray(value)) headers.set(name, value.join(", "));
      else if (value !== undefined) headers.set(name, value);
    }

    let accountId = null;
    const bearer = headers.get("authorization") ?? "";
    const deviceCredentialMatch = bearer.match(/^Bearer ([0-9a-f]{64})$/i);
    if (deviceCredentialMatch) {
      const credentialDigest = createHash("sha256").update(deviceCredentialMatch[1].toLowerCase(), "utf8").digest("hex");
      accountId = await db.prepare(
        "SELECT devices.account_id AS accountId FROM devices JOIN accounts ON accounts.id = devices.account_id WHERE devices.credential_digest = ? AND devices.revoked_at IS NULL AND accounts.status = 'active' LIMIT 1",
      ).bind(credentialDigest).first("accountId");
    } else {
      const developerRequest = new Request("https://app.riftpulse.me/api/v1/realtime", { headers });
      const developerSession = await getDeveloperSession(developerRequest, env);
      if (developerSession) {
        accountId = developerSession.userId;
      } else {
        const auth = createAuth(env);
        if (!auth) return socket.destroy();
        const session = await auth.api.getSession({ headers });
        accountId = session?.user?.id ?? null;
      }
    }
    if (!accountId) return socket.destroy();
    wss.handleUpgrade(req, socket, head, (ws) => {
      if (!socketsByAccount.has(accountId)) socketsByAccount.set(accountId, new Set());
      const sockets = socketsByAccount.get(accountId);
      sockets.add(ws);
      ws.on("close", () => {
        sockets.delete(ws);
        if (sockets.size === 0) socketsByAccount.delete(accountId);
      });
    });
  } catch { socket.destroy(); }
});

server.listen(PORT, "0.0.0.0", () => console.log(`RiftPulse Railway API listening on ${PORT}`));

let shuttingDown = false;
async function shutdown() {
  if (shuttingDown) return;
  shuttingDown = true;
  await Promise.allSettled([stopTikTokEulerConnector(), stopDevConnector?.()]);
  for (const client of wss.clients) {
    try { client.close(1001, "RiftPulse API shutting down"); } catch {}
  }
  server.close(() => process.exit(0));
  const forceExit = setTimeout(() => process.exit(1), 5_000);
  forceExit.unref();
}
process.once("SIGTERM", () => void shutdown());
process.once("SIGINT", () => void shutdown());
