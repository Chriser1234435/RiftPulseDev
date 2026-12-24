import type { Env } from "./env.ts";
import { API_VERSION, PROVIDERS, SUPPORTED_MODULES, validateCreatePairingChallenge, validateClaimPairing } from "../packages/contracts/src/v1.ts";
import type { NormalizedProviderEvent, ProviderHealthSnapshot } from "../packages/contracts/src/chat-v1.ts";
import { aggregateViewerCounts, emptyProviderHealth, normalizePlatformProviderEvent, normalizeTikTokChatMessage, normalizeTikTokProviderEvent, normalizeTwitchChatMessage, normalizeYouTubeChatMessage, normalizeYouTubeProviderEvent } from "../packages/shared/src/chat.ts";
import { persistNormalizedChatMessage } from "../packages/shared/src/chat-persistence.ts";
import { persistNormalizedProviderEvent } from "../packages/shared/src/provider-event-persistence.ts";
import { beatSaverSongName, parseSongRequestCommand } from "../packages/shared/src/song-requests.ts";
import { verifyTikTokConnectorSignature } from "../packages/shared/src/tiktok-connector-signature.ts";
import { verifyTwitchEventSubSignature } from "../packages/shared/src/twitch-eventsub.ts";
import { createOAuthState, createPkceChallenge, createPkceVerifier, digestOAuthState } from "../packages/shared/src/oauth-state.ts";
import { beginTwitchOAuth, completeTwitchOAuth } from "../packages/shared/src/twitch-oauth.ts";
import { decryptProviderToken, encryptProviderToken } from "../packages/shared/src/provider-token-vault.ts";
import { disconnectProvider, ensureFreshTwitchProviderTokens, persistProviderTokens, readProviderTokens } from "../packages/shared/src/provider-connections.ts";
import { claimPairingChallenge, createPairingChallenge, digestDeviceCredential } from "../packages/shared/src/pairing.ts";
import { DAILY_WHEEL_ROLL_RANGE, DAILY_WHEEL_PRIZES, selectDailyWheelPrize } from "../packages/shared/src/daily-wheel.ts";
import { requestDailyWheelDiscount } from "../packages/shared/src/daily-wheel-paddle.ts";
import { createAuth } from "./auth.ts";
import { handleAudioRequest } from "./audio.ts";
import { handleBillingRequest } from "./billing.ts";
import {
  createDeveloperSessionToken,
  DEVELOPER_SESSION_COOKIE,
  DEVELOPER_SESSION_SECONDS,
  ensureDeveloperAccount,
  getDeveloperSession,
  getDeveloperSessionEmail,
  isDeveloperEmail,
} from "./developer-session.ts";
export { ChatRoom } from "./chat-room.ts";

const VERSION = "0.7.0";
const JSON_HEADERS = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" };
const PRELAUNCH_HTML = "\u003c!doctype html\u003e\n\u003chtml lang=\"en\"\u003e\n\u003chead\u003e\n\u003cmeta charset=\"utf-8\"\u003e\n\u003cmeta name=\"viewport\" content=\"width=device-width,initial-scale=1,viewport-fit=cover\"\u003e\n\u003cmeta name=\"robots\" content=\"noindex,nofollow\"\u003e\n\u003cmeta name=\"theme-color\" content=\"#05040a\"\u003e\n\u003ctitle\u003eRiftPulse &mdash; Coming Soon\u003c/title\u003e\n\u003cstyle\u003e\n*{box-sizing:border-box}\n:root{color-scheme:dark;--pink:#e000ff;--violet:#853cff;--cyan:#00e9ef;--muted:#aaa9bc}\nhtml,body{margin:0;min-height:100%;background:#05040a;color:#f7f5ff;font-family:Inter,ui-sans-serif,system-ui,-apple-system,BlinkMacSystemFont,\"Segoe UI\",sans-serif}\nbody{min-height:100vh;overflow-x:hidden;background:radial-gradient(ellipse at 14% 15%,rgba(203,0,255,.18),transparent 36%),radial-gradient(ellipse at 88% 82%,rgba(0,226,239,.14),transparent 38%),#05040a}\nbody:before,body:after{content:\"\";position:fixed;z-index:0;pointer-events:none;width:36vw;height:36vw;min-width:260px;min-height:260px;border-radius:50%;filter:blur(90px);opacity:.17;animation:drift 12s ease-in-out infinite alternate}\nbody:before{background:#c600ff;top:-19vw;left:-14vw}\nbody:after{background:#00dce9;right:-17vw;bottom:-19vw;animation-delay:-5s}\n@keyframes drift{to{transform:translate3d(5vw,4vh,0) scale(1.12)}}\n.shell{position:relative;z-index:1;min-height:100vh;display:grid;place-items:center;padding:28px}\n.panel{position:relative;width:min(100%,700px);padding:clamp(28px,6vw,64px);overflow:hidden;text-align:center;border:1px solid rgba(180,126,255,.25);border-radius:32px;background:linear-gradient(145deg,rgba(17,13,28,.94),rgba(7,8,15,.97));box-shadow:0 30px 110px rgba(0,0,0,.58),inset 0 1px rgba(255,255,255,.04)}\n.panel:before{content:\"\";position:absolute;inset:0 10% auto;height:1px;background:linear-gradient(90deg,transparent,var(--pink),var(--cyan),transparent);opacity:.9}\n.logo{display:block;width:min(44vw,230px);height:auto;margin:0 auto 20px;mix-blend-mode:screen;filter:drop-shadow(0 0 30px rgba(166,35,255,.22))}\n.eyebrow{font-size:10px;font-weight:850;letter-spacing:.3em;color:#c8a2ff;text-transform:uppercase}\n.rule{width:112px;height:2px;margin:22px auto 28px;border-radius:9px;background:linear-gradient(90deg,var(--pink),#924cff,var(--cyan));box-shadow:0 0 22px rgba(176,45,255,.6)}\nh1{font-size:clamp(40px,8vw,70px);line-height:.98;letter-spacing:-.065em;margin:0 0 21px;background:linear-gradient(100deg,#fff 8%,#e8c4ff 42%,#72f8fa 100%);-webkit-background-clip:text;background-clip:text;color:transparent}\np{max-width:480px;margin:0 auto;color:var(--muted);font-size:15px;line-height:1.8}\n.date{display:inline-flex;flex-direction:column;gap:8px;margin:32px auto 25px;padding:17px 30px;border:1px solid rgba(174,100,255,.35);border-radius:16px;background:linear-gradient(120deg,rgba(183,34,255,.10),rgba(0,227,239,.07));box-shadow:inset 0 1px rgba(255,255,255,.035)}\n.date span{font-size:9px;font-weight:850;letter-spacing:.25em;color:#b9a0dc}\n.date strong{font-size:21px;letter-spacing:.06em;color:#fff}\n.access{display:inline-flex;align-items:center;justify-content:center;gap:10px;margin-top:29px;padding:13px 20px;border:1px solid rgba(0,231,239,.42);border-radius:12px;color:#f9f6ff;text-decoration:none;font-weight:800;font-size:12px;letter-spacing:.04em;background:linear-gradient(100deg,rgba(195,0,255,.16),rgba(0,226,239,.10));transition:transform .2s,border-color .2s,box-shadow .2s}\n.access:hover{transform:translateY(-2px);border-color:var(--cyan);box-shadow:0 0 26px rgba(0,220,239,.15)}\n.access span{font-size:17px;color:var(--cyan)}\n.footer{margin-top:27px;font-size:9px;font-weight:800;letter-spacing:.24em;color:#66647a}\n@media(max-width:520px){.shell{padding:15px}.panel{padding:34px 22px 29px;border-radius:23px}.logo{width:min(49vw,190px);margin-bottom:18px}.eyebrow{font-size:9px;letter-spacing:.22em}h1{font-size:clamp(39px,11vw,54px)}p{font-size:13px}.date{margin:27px auto 18px;padding:15px 22px}.date strong{font-size:18px}.access{margin-top:23px}}\n@media(prefers-reduced-motion:reduce){*,*:before,*:after{animation:none!important;transition:none!important}}\n\u003c/style\u003e\n\u003c/head\u003e\n\u003cbody\u003e\n\u003cmain class=\"shell\"\u003e\n\u003csection class=\"panel\"\u003e\n\u003cimg class=\"logo\" src=\"/images/riftpulse-wordmark.webp\" alt=\"RiftPulse logo\"\u003e\n\u003cdiv class=\"eyebrow\"\u003eTHE NEXT BEAT IS ALMOST HERE\u003c/div\u003e\n\u003cdiv class=\"rule\"\u003e\u003c/div\u003e\n\u003ch1\u003eYou are too early.\u003c/h1\u003e\n\u003cp\u003eRiftPulse is getting ready for launch. We are putting the finishing touches on the experience before opening the doors.\u003c/p\u003e\n\u003cdiv class=\"date\"\u003e\u003cspan\u003ePUBLIC RELAUNCH\u003c/span\u003e\u003cstrong\u003eDECEMBER 26, 2026\u003c/strong\u003e\u003c/div\u003e\n\u003cp\u003eThanks for being here before the first beat drops.\u003c/p\u003e\n\u003ca class=\"access\" href=\"/developer-access\"\u003ePrivate developer sign in \u003cspan aria-hidden=\"true\"\u003e&rarr;\u003c/span\u003e\u003c/a\u003e\n\u003cdiv class=\"footer\"\u003eRIFTPULSE \u0026nbsp;&middot;\u0026nbsp; BUILT FOR THE BEAT\u003c/div\u003e\n\u003c/section\u003e\n\u003c/main\u003e\n\u003c/body\u003e\n\u003c/html\u003e";
const DEVELOPER_ACCESS_HTML = "\u003c!doctype html\u003e\n\u003chtml lang=\"en\"\u003e\n\u003chead\u003e\n\u003cmeta charset=\"utf-8\"\u003e\n\u003cmeta name=\"viewport\" content=\"width=device-width,initial-scale=1,viewport-fit=cover\"\u003e\n\u003cmeta name=\"robots\" content=\"noindex,nofollow\"\u003e\n\u003cmeta name=\"theme-color\" content=\"#05040a\"\u003e\n\u003ctitle\u003eRiftPulse - Developer Access\u003c/title\u003e\n\u003cstyle\u003e\n*{box-sizing:border-box}\n:root{color-scheme:dark;--pink:#e000ff;--cyan:#00e9ef;--muted:#aaa9bc}\nhtml,body{margin:0;min-height:100%;background:#05040a;color:#f7f5ff;font-family:Inter,ui-sans-serif,system-ui,-apple-system,BlinkMacSystemFont,\"Segoe UI\",sans-serif}\nbody{min-height:100vh;background:radial-gradient(ellipse at 15% 15%,rgba(203,0,255,.17),transparent 38%),radial-gradient(ellipse at 90% 85%,rgba(0,226,239,.12),transparent 38%),#05040a}\n.shell{min-height:100vh;display:grid;place-items:center;padding:18px}\n.panel{position:relative;width:min(100%,460px);padding:clamp(24px,5vw,38px);border:1px solid rgba(180,126,255,.25);border-radius:25px;background:linear-gradient(145deg,rgba(17,13,28,.96),rgba(7,8,15,.98));box-shadow:0 28px 100px rgba(0,0,0,.58)}\n.panel:before{content:\"\";position:absolute;inset:0 12% auto;height:1px;background:linear-gradient(90deg,transparent,var(--pink),var(--cyan),transparent)}\n.logo{display:block;width:112px;height:auto;margin:0 auto 15px;mix-blend-mode:screen;filter:drop-shadow(0 0 20px rgba(166,35,255,.18))}\n.eyebrow{text-align:center;font-size:9px;font-weight:850;letter-spacing:.27em;color:#c8a2ff;text-transform:uppercase}\nh1{text-align:center;font-size:32px;letter-spacing:-.05em;margin:10px 0 9px;background:linear-gradient(100deg,#fff,#d8b0ff 55%,#76f6fa);-webkit-background-clip:text;background-clip:text;color:transparent}\n.intro{text-align:center;color:var(--muted);font-size:13px;line-height:1.7;margin:0 0 22px}\n.field{display:grid;gap:9px;margin:0 0 15px}\n.field label{font-size:10px;color:#d3cce0;font-weight:800;letter-spacing:.12em}\n.field input{width:100%;padding:14px;border:1px solid #393044;border-radius:10px;background:#0b0912;color:#fff;font:inherit;font-size:15px;outline:none}\n.field input:focus{border-color:#a54aff;box-shadow:0 0 0 3px rgba(165,74,255,.13)}\n.submit{display:flex;align-items:center;justify-content:center;width:100%;padding:14px;border:1px solid rgba(0,231,239,.45);border-radius:10px;background:linear-gradient(100deg,#a800d8,#693de8 55%,#00aebc);color:#fff;font:inherit;font-size:13px;font-weight:850;cursor:pointer;transition:transform .18s,filter .18s}\n.submit:hover{transform:translateY(-1px);filter:brightness(1.1)}\n.submit:disabled{opacity:.55;cursor:wait;transform:none}\n.status{min-height:20px;margin:13px 2px 0;color:#b8a8ce;font-size:11px;line-height:1.55;text-align:center}\n.status[data-kind=\"error\"]{color:#ff9ab6}\n.status[data-kind=\"success\"]{color:#7af0cb}\n.back{display:block;margin-top:17px;text-align:center;color:#9993a9;text-decoration:none;font-size:11px}\n.back:hover{color:#fff}\n.small{margin-top:16px;color:#686477;font-size:10px;text-align:center;line-height:1.5}\n@media(max-width:520px){.shell{padding:12px}.panel{padding:25px 19px 22px;border-radius:20px}.logo{width:96px}h1{font-size:28px}}\n@media(prefers-reduced-motion:reduce){*{transition:none!important}}\n\u003c/style\u003e\n\u003c/head\u003e\n\u003cbody\u003e\n\u003cmain class=\"shell\"\u003e\n\u003csection class=\"panel\"\u003e\n\u003cimg class=\"logo\" src=\"/images/riftpulse-wordmark.webp\" alt=\"RiftPulse logo\"\u003e\n\u003cdiv class=\"eyebrow\"\u003ePRIVATE DEVELOPER ACCESS\u003c/div\u003e\n\u003ch1\u003eWelcome back.\u003c/h1\u003e\n\u003cp class=\"intro\"\u003eEnter your approved developer email to open the RiftPulse preview.\u003c/p\u003e\n\u003cform id=\"login-form\" novalidate\u003e\n\u003cdiv class=\"field\"\u003e\n\u003clabel for=\"developer-email\"\u003eDEVELOPER EMAIL\u003c/label\u003e\n\u003cinput id=\"developer-email\" name=\"email\" type=\"email\" maxlength=\"254\" autocomplete=\"username\" autocapitalize=\"none\" spellcheck=\"false\" placeholder=\"Enter your email address\" required\u003e\n\u003c/div\u003e\n\u003cbutton class=\"submit\" id=\"login-button\" type=\"submit\"\u003eLogin\u003c/button\u003e\n\u003cdiv class=\"status\" id=\"status\" role=\"status\" aria-live=\"polite\"\u003e\u003c/div\u003e\n\u003c/form\u003e\n\u003ca class=\"back\" href=\"/\"\u003e\u0026#8592; Back to the waiting page\u003c/a\u003e\n\u003cdiv class=\"small\"\u003ePrivate access is limited to approved developer email addresses.\u003c/div\u003e\n\u003c/section\u003e\n\u003c/main\u003e\n\u003cscript\u003e\nconst form=document.getElementById(\"login-form\");\nconst emailInput=document.getElementById(\"developer-email\");\nconst loginButton=document.getElementById(\"login-button\");\nconst statusLine=document.getElementById(\"status\");\nform.addEventListener(\"submit\",async event=\u003e{\n  event.preventDefault();\n  const email=emailInput.value.trim().toLowerCase();\n  if(!emailInput.checkValidity()){statusLine.dataset.kind=\"error\";statusLine.textContent=\"Enter a valid email address.\";emailInput.focus();return;}\n  loginButton.disabled=true;\n  loginButton.textContent=\"Logging in...\";\n  statusLine.dataset.kind=\"info\";\n  statusLine.textContent=\"Checking developer access...\";\n  try{\n    const response=await fetch(\"/api/v1/developer-access/login\",{\n      method:\"POST\",\n      credentials:\"include\",\n      cache:\"no-store\",\n      headers:{\"content-type\":\"application/json\"},\n      body:JSON.stringify({email})\n    });\n    const data=await response.json().catch(()=\u003e({}));\n    if(!response.ok||data.authorized!==true){\n      throw new Error(data.error?.message||\"That email is not approved for developer access.\");\n    }\n    statusLine.dataset.kind=\"success\";\n    statusLine.textContent=\"Access approved. Opening RiftPulse...\";\n    window.location.replace(\"/developer-dashboard\");\n  }catch(error){\n    statusLine.dataset.kind=\"error\";\n    statusLine.textContent=error instanceof Error?error.message:\"Login failed. Try again.\";\n    loginButton.disabled=false;\n    loginButton.textContent=\"Login\";\n  }\n});\n\u003c/script\u003e\n\u003c/body\u003e\n\u003c/html\u003e";
function htmlResponse(html: string): Response {
  return new Response(html, { status: 200, headers: {
    "content-type": "text/html; charset=utf-8", "cache-control": "no-store, max-age=0",
    "cdn-cache-control": "no-store", "pragma": "no-cache", "x-robots-tag": "noindex, nofollow",
    "referrer-policy": "strict-origin-when-cross-origin", "x-content-type-options": "nosniff"
  }});
}
async function getDeveloperAccess(request: Request, env: Env) {
  const email = await getDeveloperSessionEmail(request, env);
  if (!email) return { authorized: false, authenticated: false, email: null as string | null };
  return { authorized: true, authenticated: true, email };
}

function isPublicServiceApi(request: Request): boolean {
  const path = new URL(request.url).pathname;
  const method = request.method.toUpperCase();
  if (path === "/api/v1/health" && method === "GET") return true;
  if (path === "/api/v1/version" && method === "GET") return true;
  if (path.startsWith("/api/v1/device/")) return true;
  if (path === "/api/v1/pairing/challenges" && method === "POST") return true;
  if (path === "/api/v1/pairing/challenges/create" && method === "GET") return true;
  if (path === "/api/v1/pairing/resume" && method === "POST") return true;
  if (/^\/api\/v1\/pairing\/challenges\/[0-9a-f-]{36}$/i.test(path) && method === "GET") return true;
  if (path === "/api/v1/providers/tiktok/ingest" && method === "POST") return true;
  if (path === "/api/v1/providers/twitch/webhook" && method === "POST") return true;
  if (path === "/api/v1/internal/tiktok/accounts" && method === "GET") return true;
  if (path === "/api/v1/internal/tiktok/status" && method === "POST") return true;
  if (path === "/api/v1/billing/paddle/webhook" && method === "POST") return true;
  return false;
}

function jsonError(status: number, code: string, message: string, requestId?: string): Response {
  return Response.json({ error: { code, message, ...(requestId ? { requestId } : {}) } }, {
    status, headers: JSON_HEADERS,
  });
}

function isJson(request: Request): boolean {
  return (request.headers.get("content-type") ?? "").toLowerCase().includes("application/json");
}

async function readJson(request: Request): Promise<unknown> {
  const contentLength = Number(request.headers.get("content-length") ?? "0");
  if (Number.isFinite(contentLength) && contentLength > 4096) throw new Error("body_too_large");
  const raw = await request.text();
  if (new TextEncoder().encode(raw).byteLength > 4096) throw new Error("body_too_large");
  try { return JSON.parse(raw) as unknown; } catch { throw new Error("invalid_json"); }
}

type AuthContext = { ok: true; userId: string; email: string; auth: any } |
  { ok: false; status: 401 | 503; code: string; message: string };

async function getAuthContext(request: Request, env: Env): Promise<AuthContext> {
  const developerSession = await getDeveloperSession(request, env);
  if (developerSession) {
    return { ok: true, userId: developerSession.userId, email: developerSession.email, auth: null };
  }
  const auth = createAuth(env);
  if (!auth) return { ok: false, status: 503, code: "auth_not_configured", message: "Local authentication is not configured." };
  const session = await auth.api.getSession({ headers: request.headers });
  if (!session?.user?.id) return { ok: false, status: 401, code: "authentication_required", message: "Sign in to RiftPulse to continue." };
  return { ok: true, userId: session.user.id, email: typeof session.user.email === "string" ? session.user.email.trim().toLowerCase() : "", auth };
}

async function getDeviceAuthContext(request: Request, env: Env): Promise<AuthContext> {
  if (!env.DB) return { ok: false, status: 503, code: "database_unavailable", message: "Device authentication storage is not configured." };
  const bearer = request.headers.get("authorization") ?? "";
  const match = bearer.match(/^Bearer ([0-9a-f]{64})$/i);
  if (!match) return { ok: false, status: 401, code: "device_authentication_required", message: "A valid paired-device credential is required." };
  const digestBytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(match[1].toLowerCase()));
  const digest = Array.from(new Uint8Array(digestBytes), byte => byte.toString(16).padStart(2, "0")).join("");
  const row = await env.DB.prepare(
    "SELECT devices.account_id AS accountId FROM devices JOIN accounts ON accounts.id = devices.account_id WHERE devices.credential_digest = ? AND devices.revoked_at IS NULL AND accounts.status = 'active' LIMIT 1",
  ).bind(digest).first<{ accountId: string }>();
  if (!row?.accountId) return { ok: false, status: 401, code: "device_credential_invalid", message: "The paired-device credential is invalid or revoked." };
  return { ok: true, userId: row.accountId, email: "", auth: null };
}

async function registerPairingChallenge(input: unknown, env: Env, requestId: string): Promise<Response> {
  if (!env.DB) return jsonError(503, "database_unavailable", "Local database binding is not configured.", requestId);
  if (!env.PAIRING_HMAC_KEY || env.PAIRING_HMAC_KEY.length < 32) {
    return jsonError(503, "pairing_not_configured", "Pairing security is not configured.", requestId);
  }
  const parsed = validateCreatePairingChallenge(input);
  if (!parsed.ok) return Response.json({
    error: { code: "validation_failed", message: "Pairing challenge fields are invalid.", requestId },
    issues: parsed.issues,
  }, { status: 400, headers: JSON_HEADERS });

  const result = await createPairingChallenge(env.DB, {
    ...parsed.value, challengeId: crypto.randomUUID(), now: new Date(),
  }, env.PAIRING_HMAC_KEY);
  if (!result.ok) {
    if (result.reason === "code_conflict") return jsonError(409, "code_collision", "Choose a new five-digit code and retry.", requestId);
    if (result.reason === "too_many_active") return jsonError(429, "too_many_active_challenges", "Too many active challenges for this device.", requestId);
    return jsonError(503, "pairing_store_unavailable", "Could not store the pairing challenge.", requestId);
  }

  // Deliberately do not echo the code, device credential, or their digests.
  return Response.json({
    challengeId: result.challengeId, status: "pending", expiresAt: result.expiresAt, pollAfterMs: 1500,
  }, { status: 201, headers: JSON_HEADERS });
}

async function publishChatMessage(env: Env, accountId: string, message: {
  id: string; provider: "twitch" | "youtube" | "kick" | "tiktok"; externalMessageId: string;
  channelId: string; channelName: string; senderId: string; senderName: string; text: string;
  sentAt: string; receivedAt: string; badges: { moderator: boolean; subscriber: boolean; verified: boolean };
}): Promise<void> {
  if (!env.CHAT_ROOM) return;
  try {
    const roomId = env.CHAT_ROOM.idFromName(accountId);
    const room = env.CHAT_ROOM.get(roomId);
    await room.fetch(new Request("https://chat-room/publish", {
      method: "POST", headers: { "content-type": "application/json" },
      body: JSON.stringify({ type: "chat.message", message }),
    }));
  } catch { /* Chat history remains durable; realtime delivery is best-effort. */ }
}

async function publishProviderEvent(env: Env, accountId: string, event: NormalizedProviderEvent): Promise<void> {
  if (!env.CHAT_ROOM) return;
  try {
    const roomId = env.CHAT_ROOM.idFromName(accountId);
    const room = env.CHAT_ROOM.get(roomId);
    await room.fetch(new Request("https://chat-room/publish", {
      method: "POST", headers: { "content-type": "application/json" },
      body: JSON.stringify({ type: "provider.event", event }),
    }));
  } catch { /* Event history remains durable; realtime delivery is best-effort. */ }
}



type IncomingSongRequestChat = {
  provider: "twitch" | "youtube" | "tiktok";
  senderId: string;
  senderName: string;
  text: string;
  receivedAt: string;
};
type SongRequestQueueRow = {
  id: string;
  provider: string;
  requesterName: string;
  beatsaverKey: string | null;
  songName: string | null;
  status: "queued" | "playing" | "downloaded" | "played" | "rejected" | "failed";
  resultCode: string | null;
  createdAt: string;
};

async function publishSongRequest(env: Env, accountId: string, request: SongRequestQueueRow): Promise<void> {
  if (!env.CHAT_ROOM) return;
  try {
    const room = env.CHAT_ROOM.get(env.CHAT_ROOM.idFromName(accountId));
    await room.fetch(new Request("https://chat-room/publish", {
      method: "POST", headers: { "content-type": "application/json" },
      body: JSON.stringify({ type: "song.request", request }),
    }));
  } catch {
    // The queue is durable in D1; realtime delivery is best-effort.
  }
}

async function listSongRequestQueue(db: NonNullable<Env["DB"]>, accountId: string) {
  return db.prepare(
    "SELECT id, provider, requester_name AS requesterName, beatsaver_key AS beatsaverKey, song_name AS songName, status, result_code AS resultCode, requested_at AS createdAt FROM song_requests WHERE account_id = ? AND status IN ('queued', 'playing') ORDER BY CASE WHEN status = 'playing' THEN 0 ELSE 1 END, requested_at ASC",
  ).bind(accountId).all<SongRequestQueueRow>();
}

async function listSongRequestHistory(db: NonNullable<Env["DB"]>, accountId: string) {
  return db.prepare(
    "SELECT id, provider, requester_name AS requesterName, beatsaver_key AS beatsaverKey, song_name AS songName, status, result_code AS resultCode, requested_at AS createdAt FROM song_requests WHERE account_id = ? AND status IN ('downloaded', 'played', 'rejected', 'failed') ORDER BY requested_at DESC LIMIT 15",
  ).bind(accountId).all<SongRequestQueueRow>();
}

async function listSongRequestBlocklist(db: NonNullable<Env["DB"]>, accountId: string) {
  return db.prepare(
    "SELECT id, beatsaver_key AS beatsaverKey, song_name AS songName, created_at AS createdAt FROM song_request_blocklist WHERE account_id = ? ORDER BY created_at DESC LIMIT 500",
  ).bind(accountId).all<{ id: string; beatsaverKey: string; songName: string; createdAt: string }>();
}

/** Convert a newly persisted viewer chat message into a validated BeatSaver queue entry. */
async function processSongRequestChatMessage(
  env: Env,
  accountId: string,
  message: IncomingSongRequestChat,
): Promise<void> {
  const db = env.DB;
  if (!db || (message.provider !== "twitch" && message.provider !== "youtube" && message.provider !== "tiktok")) return;

  try {
    const setting = await db.prepare(
      "SELECT enabled, settings_json AS settingsJson FROM module_settings WHERE account_id = ? AND module_key = 'bsr-song-request' LIMIT 1",
    ).bind(accountId).first<{ enabled: number; settingsJson: string }>();
    if (setting && setting.enabled !== 1) return;

    let settings: Record<string, unknown> = {};
    try {
      const parsed = setting?.settingsJson ? JSON.parse(setting.settingsJson) as unknown : {};
      if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) settings = parsed as Record<string, unknown>;
    } catch { settings = {}; }
    const configuredCommand = typeof settings.command === "string"
      && /^![a-z0-9_-]{1,19}$/i.test(settings.command.trim()) ? settings.command.trim() : "!BSR";
    const parsed = parseSongRequestCommand(message.text, configuredCommand);
    if (!parsed.matched) return;

    const id = crypto.randomUUID();
    const now = new Date().toISOString();
    const requesterId = (message.provider + ":" + message.senderId).slice(0, 128);
    const requesterName = (message.senderName || "Viewer").trim().slice(0, 80) || "Viewer";
    const rawInput = parsed.rawInput.slice(0, 300);
    let status: SongRequestQueueRow["status"] = "queued";
    let resultCode: string | null = null;
    let beatsaverKey: string | null = parsed.mapKey;
    let songName: string | null = null;

    if (parsed.error) {
      status = "rejected";
      resultCode = parsed.error;
    } else if (settings.queueOpen === false) {
      status = "rejected";
      resultCode = "queue_closed";
    } else {
      if (beatsaverKey) {
        const blocked = await db.prepare(
          "SELECT id FROM song_request_blocklist WHERE account_id = ? AND beatsaver_key = ? LIMIT 1",
        ).bind(accountId, beatsaverKey).first<{ id: string }>();
        if (blocked) {
          status = "rejected";
          resultCode = "song_blocklisted";
        }
      }
      const cooldownSeconds = typeof settings.requesterCooldownSeconds === "number"
        && Number.isFinite(settings.requesterCooldownSeconds)
        ? Math.max(0, Math.min(30, Math.floor(settings.requesterCooldownSeconds))) : 30;
      if (status === "queued" && cooldownSeconds > 0) {
        const cutoff = new Date(Date.now() - cooldownSeconds * 1000).toISOString();
        const recent = await db.prepare(
          "SELECT id FROM song_requests WHERE account_id = ? AND requester_id = ? AND requested_at >= ? AND status IN ('queued', 'playing', 'played') ORDER BY requested_at DESC LIMIT 1",
        ).bind(accountId, requesterId, cutoff).first<{ id: string }>();
        if (recent) {
          status = "rejected";
          resultCode = "requester_cooldown";
        }
      }

      if (status === "queued") {
        const duplicate = await db.prepare(
          "SELECT id FROM song_requests WHERE account_id = ? AND beatsaver_key = ? AND status IN ('queued', 'playing') LIMIT 1",
        ).bind(accountId, beatsaverKey).first<{ id: string }>();
        if (duplicate) {
          status = "rejected";
          resultCode = "already_queued";
        }
      }

      if (status === "queued") {
        const requesterQueue = await db.prepare(
          "SELECT COUNT(*) AS total FROM song_requests WHERE account_id = ? AND requester_id = ? AND status IN ('queued', 'playing')",
        ).bind(accountId, requesterId).first<{ total: number }>();
        const queueLimit = typeof settings.queueLimit === "number" && Number.isFinite(settings.queueLimit)
          ? Math.max(1, Math.min(10, Math.floor(settings.queueLimit))) : 10;
        if ((requesterQueue?.total ?? 0) >= queueLimit) {
          status = "rejected";
          resultCode = "requester_queue_full";
        }
      }

      if (status === "queued" && beatsaverKey) {
        try {
          const response = await fetch("https://api.beatsaver.com/maps/id/" + encodeURIComponent(beatsaverKey), {
            headers: { accept: "application/json", "user-agent": "RiftPulse/1.0 song-requests" },
          });
          if (response.status === 404) {
            status = "rejected";
            resultCode = "map_not_found";
          } else if (!response.ok) {
            status = "failed";
            resultCode = "beatsaver_unavailable";
          } else {
            const payload: unknown = await response.json();
            songName = beatSaverSongName(payload);
            if (!songName) {
              status = "failed";
              resultCode = "invalid_beatsaver_response";
            }
          }
        } catch {
          status = "failed";
          resultCode = "beatsaver_unavailable";
        }
      }
    }

    const inserted = await db.prepare(
      "INSERT INTO song_requests (id, account_id, device_id, provider, requester_id, requester_name, raw_input, beatsaver_key, song_name, status, result_code, requested_at, updated_at) VALUES (?, ?, NULL, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
    ).bind(id, accountId, message.provider, requesterId, requesterName, rawInput, beatsaverKey,
      songName, status, resultCode, message.receivedAt || now, now).run();
    if (!inserted.success) {
      // A concurrent request for the same active map can hit the partial unique index.
      if (beatsaverKey && status === "queued") console.info("song_request_duplicate_race");
      return;
    }
    await publishSongRequest(env, accountId, {
      id, provider: message.provider, requesterName, beatsaverKey: beatsaverKey ?? "",
      songName, status, resultCode, createdAt: message.receivedAt || now,
    });
  } catch {
    // Song-request failures must never interrupt the existing cross-platform chat pipeline.
    console.warn("song_request_processing_failed");
  }
}

function isTrustedMutationOrigin(request: Request, env: Env): boolean {
  const origin = request.headers.get("origin");
  if (!origin) return false;
  const configured = (env.TRUSTED_ORIGINS ?? env.APP_BASE_URL ?? "").split(",").map(value => value.trim()).filter(Boolean);
  const allowed = configured.flatMap(value => {
    try { return [new URL(value).origin]; } catch { return []; }
  });
  return allowed.includes(origin);
}

function readCookie(request: Request, name: string): string | null {
  const header = request.headers.get("cookie") ?? "";
  for (const part of header.split(";")) {
    const index = part.indexOf("=");
    if (index < 0 || part.slice(0, index).trim() !== name) continue;
    return part.slice(index + 1).trim() || null;
  }
  return null;
}

function youtubeApiErrorReason(payload: unknown): string | null {
  if (!payload || typeof payload !== "object" || Array.isArray(payload)) return null;
  const root = payload as Record<string, unknown>;
  const error = root.error && typeof root.error === "object" && !Array.isArray(root.error)
    ? root.error as Record<string, unknown> : null;
  if (!error) return null;
  const errors = Array.isArray(error.errors) ? error.errors : [];
  const item = errors.find(value => value && typeof value === "object" && !Array.isArray(value)
    && typeof (value as Record<string, unknown>).reason === "string") as Record<string, unknown> | undefined;
  const candidate = typeof item?.reason === "string" ? item.reason
    : typeof error.status === "string" ? error.status : null;
  return candidate && /^[A-Za-z0-9_.-]{1,80}$/.test(candidate) ? candidate : null;
}

function youtubeApiDetailCode(reason: string | null, stage: "broadcast" | "live_chat"): string {
  const normalized = (reason ?? "http_error").replace(/([a-z0-9])([A-Z])/g, "$1_$2")
    .toLowerCase().replace(/[^a-z0-9_]/g, "_").replace(/_+/g, "_").slice(0, 48);
  return `youtube_${stage}_${normalized}`;
}

async function writeYouTubeHealth(
  db: NonNullable<Env["DB"]>,
  accountId: string,
  status: "healthy" | "degraded",
  detailCode: string | null,
  now: Date,
): Promise<boolean> {
  const observedAt = now.toISOString();
  // Health is a heartbeat, not an event log. Persist state transitions immediately,
  // but cap unchanged-state writes to one per minute to protect the D1 daily allowance.
  const heartbeatCutoff = new Date(now.getTime() - 60_000).toISOString();
  const result = await db.prepare(
    "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'youtube', ?, NULL, ?, ?, NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = excluded.status, viewer_count = NULL, observed_at = excluded.observed_at, detail_code = excluded.detail_code, viewer_count_observed_at = NULL WHERE integration_health.status <> excluded.status OR integration_health.detail_code IS NOT excluded.detail_code OR integration_health.observed_at <= ?",
  ).bind(crypto.randomUUID(), accountId, status, observedAt, detailCode, heartbeatCutoff).run();
  return result.success;
}

function youtubeStateCookie(state: string | null, secure: boolean): string {
  // Google returns to the app homepage, so the state cookie must be sent there.
  const base = "rp_youtube_oauth_state=" + (state ?? "") + "; Path=/; HttpOnly; SameSite=Lax; Max-Age=" + (state ? "600" : "0");
  return secure ? base + "; Secure" : base;
}

function resolveTwitchRedirectUri(env: Env): string | null {
  if (!env.APP_BASE_URL) return null;
  try {
    const appUrl = new URL(env.APP_BASE_URL);
    // Twitch's homepage redirect URI is registered without a trailing slash.
    // Preserve the exact origin string for authorization and token exchange.
    const redirectUri = env.TWITCH_REDIRECT_URI?.trim() || appUrl.origin;
    const parsed = new URL(redirectUri);
    if (parsed.origin !== appUrl.origin
      || parsed.pathname !== "/"
      || parsed.username || parsed.password || parsed.search || parsed.hash
      || redirectUri !== appUrl.origin
      || (parsed.protocol !== "https:" && !["localhost", "127.0.0.1"].includes(parsed.hostname))) {
      return null;
    }
    return redirectUri;
  } catch {
    return null;
  }
}

function providerRedirect(env: Env, provider: "twitch" | "youtube", status: string, reason?: string): Response {
  let target: URL;
  try { target = new URL(env.APP_BASE_URL ?? "http://127.0.0.1:5173"); }
  catch { target = new URL("http://127.0.0.1:5173"); }
  target.pathname = "/";
  target.search = "";
  target.hash = "";
  target.searchParams.set("provider", provider);
  target.searchParams.set("status", status);
  if (reason) target.searchParams.set("reason", reason);
  return new Response(null, {
    status: 303,
    headers: {
      location: target.toString(),
      "cache-control": "no-store",
      "referrer-policy": "no-referrer",
    },
  });
}


type DailyWheelSpinRow = {
  segmentIndex: number;
  prizeKey: "none" | "mystery_preview" | "tts_24h" | "premium_monthly" | "premium_yearly";
  prizeLabel: string;
  rewardStatus: "none" | "pending" | "creating" | "issued" | "failed";
  couponCode: string | null;
  spunAt: number;
  nextSpinAt: number;
};

function secureDailyWheelRoll(): number {
  const range = 0x1_0000_0000;
  const limit = Math.floor(range / DAILY_WHEEL_ROLL_RANGE) * DAILY_WHEEL_ROLL_RANGE;
  const values = new Uint32Array(1);
  do { crypto.getRandomValues(values); } while (values[0] >= limit);
  return values[0] % DAILY_WHEEL_ROLL_RANGE;
}

async function createDailyWheelDiscount(
  env: Env,
  accountId: string,
  spin: DailyWheelSpinRow,
): Promise<{ id: string; code: string } | null> {
  if (spin.prizeKey === "none" || spin.prizeKey === "mystery_preview") return null;
  const priceId = spin.prizeKey === "tts_24h" ? env.PADDLE_TTS_24H_PRICE_ID
    : spin.prizeKey === "premium_monthly" ? env.PADDLE_PREMIUM_PRICE_ID
      : env.PADDLE_PREMIUM_YEARLY_PRICE_ID;
  if (!env.PADDLE_API_KEY || !priceId) {
    console.warn("daily_wheel_discount_not_configured", JSON.stringify({
      reason: !env.PADDLE_API_KEY ? "paddle_api_key_missing" : "wheel_prize_price_missing",
      prizeKey: spin.prizeKey,
      paddleEnv: env.PADDLE_ENV ?? "sandbox",
    }));
    return null;
  }

  const result = await requestDailyWheelDiscount({
    apiKey: env.PADDLE_API_KEY,
    environment: env.PADDLE_ENV === "live" ? "live" : "sandbox",
    accountId,
    prizeKey: spin.prizeKey,
    prizeLabel: spin.prizeLabel,
    priceId,
    spunAt: spin.spunAt,
  });
  if (!result.ok) {
    console.warn("daily_wheel_discount_create_failed", JSON.stringify({
      ...result,
      prizeKey: spin.prizeKey,
    }));
    return null;
  }
  return result.discount;
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const url = new URL(request.url);
    const requestId = crypto.randomUUID();
    // Quest uses Android HTTPS, whose method whitelist can reject PATCH.
    // Only paired-device mutations may use this explicit POST transport.
    if (request.headers.has("x-riftpulse-method")) {
      const allowedPath = /^\/api\/v1\/device\/(?:settings\/modules\/(?:chat|bsr-song-request|tts-sound-alerts)|audio\/config|song-requests\/(?:settings|[0-9a-f-]{36}))$/i.test(url.pathname);
      if (request.method !== "POST" || request.headers.get("x-riftpulse-method") !== "PATCH" || !allowedPath)
        return jsonError(405, "method_not_allowed", "Invalid device method override.", requestId);
      if (!/^Bearer [0-9a-f]{64}$/i.test(request.headers.get("authorization") ?? ""))
        return jsonError(401, "device_authentication_required", "Device credential required.", requestId);
      const headers = new Headers(request.headers);
      headers.delete("x-riftpulse-method");
      const init: RequestInit & { duplex?: "half" } = {
        method: "PATCH", headers, body: request.body, signal: request.signal, duplex: "half",
      };
      request = new Request(request.url, init);
    }
    // Authentication cookies and CSRF checks are HTTPS-only in production. Redirect
    // browser-facing custom domains and Worker previews before proxying any API calls.
    // Do not redirect Railway's internal upstream host, which terminates TLS separately.
    if (url.protocol === "http:" && (
      url.hostname === "app.riftpulse.me"
      || url.hostname === "riftpulse.me"
      || url.hostname.endsWith(".workers.dev")
    )) {
      url.protocol = "https:";
      return Response.redirect(url.toString(), 308);
    }

        if (url.pathname === "/images/riftpulse-wordmark.webp" && env.ASSETS && (request.method === "GET" || request.method === "HEAD")) {
      const logoResponse = await env.ASSETS.fetch(request);
      const headers = new Headers(logoResponse.headers);
      headers.set("cache-control", "public, max-age=86400, immutable");
      headers.set("x-content-type-options", "nosniff");
      return new Response(logoResponse.body, { status: logoResponse.status, headers });
    }
    // Serve Quest packages as downloads with their real .qmod filename.
    // A QMOD uses a ZIP container internally, but must be saved and imported as
    // a .qmod file. The static asset response has no MIME/disposition metadata,
    // so some mobile browsers relabel it as .zip based on its archive signature.
    const modDownloadMatch = /^\/downloads\/(RiftPulse[.-][A-Za-z0-9._-]+\.(?:zip|qmod|dll))$/i.exec(url.pathname);
    if (modDownloadMatch && (request.method === "GET" || request.method === "HEAD") && env.ASSETS) {
      const assetResponse = await env.ASSETS.fetch(request);
      if (!assetResponse.ok) return assetResponse;
      const headers = new Headers(assetResponse.headers);
      headers.set("content-type", "application/octet-stream");
      headers.set("content-disposition", `attachment; filename="${modDownloadMatch[1]}"`);
      headers.set("x-content-type-options", "nosniff");
      return new Response(assetResponse.body, {
        status: assetResponse.status,
        statusText: assetResponse.statusText,
        headers,
      });
    }

    if (env.DEVELOPER_EMAILS?.trim()) {
    // Route the private login page directly before the SPA asset fallback.
    const normalizedPath = url.pathname.replace(/\/+$/, "") || "/";
    if (normalizedPath === "/developer-access") {
      const access = await getDeveloperAccess(request, env);
      if (access.authorized) return Response.redirect(new URL("/developer-dashboard", request.url), 302);
      return htmlResponse(DEVELOPER_ACCESS_HTML);
    }
    // Private developer preview. Public registration is separately controlled by
    // PUBLIC_SIGNUP_ENABLED; enabling it does not disable the Coming Soon page or
    // grant access to the private developer dashboard.
    if (url.pathname === "/api/v1/developer-access" && request.method === "GET") {
      const access = await getDeveloperAccess(request, env);
      if (!access.authorized) return jsonError(access.authenticated ? 403 : 401,
        "developer_access_required", "This account is not approved for the RiftPulse developer preview.", requestId);
      return Response.json({ authorized: true, email: access.email }, { headers: JSON_HEADERS });
    }
    if (url.pathname === "/api/v1/developer-access/login" && request.method === "POST") {
      if (!isTrustedMutationOrigin(request, env)) {
        return jsonError(403, "untrusted_origin", "Login requests must come from RiftPulse.", requestId);
      }
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let payload: unknown;
      try { payload = await readJson(request); }
      catch (error) {
        const message = error instanceof Error ? error.message : "invalid_json";
        return message === "body_too_large" ? jsonError(413, "body_too_large", "Request body exceeds 4 KiB.", requestId)
          : jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId);
      }
      if (!payload || typeof payload !== "object" || Array.isArray(payload)) {
        return jsonError(400, "validation_failed", "Enter your developer email address.", requestId);
      }
      const emailValue = (payload as Record<string, unknown>).email;
      const email = typeof emailValue === "string" ? emailValue.trim().toLowerCase() : "";
      if (email.length > 254 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
        return jsonError(400, "validation_failed", "Enter a valid email address.", requestId);
      }
      if (!isDeveloperEmail(env, email)) {
        return jsonError(403, "developer_access_required", "That email is not approved for RiftPulse developer access.", requestId);
      }
      const userId = await ensureDeveloperAccount(env, email);
      if (!userId) {
        return jsonError(503, "developer_account_unavailable", "Could not create or load this developer account. Check its account status and try again.", requestId);
      }
      const token = await createDeveloperSessionToken(env, email);
      if (!token) {
        return jsonError(503, "developer_session_not_configured", "Developer session signing is not configured.", requestId);
      }
      const cookie = DEVELOPER_SESSION_COOKIE + "=" + token + "; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age=" + DEVELOPER_SESSION_SECONDS;
      return Response.json({ authorized: true, email }, {
        headers: { ...JSON_HEADERS, "set-cookie": cookie },
      });
    }
    if (url.pathname === "/api/v1/developer-access/logout" && request.method === "POST") {
      if (!isTrustedMutationOrigin(request, env)) {
        return jsonError(403, "untrusted_origin", "Logout requests must come from RiftPulse.", requestId);
      }
      return Response.json({ loggedOut: true }, {
        headers: { ...JSON_HEADERS, "set-cookie": DEVELOPER_SESSION_COOKIE + "=; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age=0" },
      });
    }
    if (url.pathname.startsWith("/api/auth/")) {
      const authPath = url.pathname;
      if (authPath === "/api/auth/sign-up/email" && request.method === "POST" && env.PUBLIC_SIGNUP_ENABLED !== "true") {
        return jsonError(403, "public_signup_disabled", "RiftPulse account registration is not open yet. Please try again after public launch.", requestId);
      }
      if (authPath === "/api/auth/sign-in/social" || authPath === "/api/auth/callback/google") {
        return jsonError(404, "google_signin_removed", "Google sign-in has been removed from Developer Access. Use your approved email and the Login button.", requestId);
      }
      const isPublicAuthRoute =
        (authPath === "/api/auth/get-session" && request.method === "GET")
        || (authPath === "/api/auth/sign-up/email" && request.method === "POST" && env.PUBLIC_SIGNUP_ENABLED === "true")
        || (authPath === "/api/auth/sign-in/email" && request.method === "POST")
        || (authPath === "/api/auth/sign-in/social" && request.method === "POST")
        || (authPath === "/api/auth/callback/google" && request.method === "GET")
        || (authPath === "/api/auth/sign-out" && request.method === "POST")
        || (authPath === "/api/auth/request-password-reset" && request.method === "POST")
        || (authPath === "/api/auth/reset-password" && request.method === "POST");
      if (!isPublicAuthRoute) {
        const access = await getDeveloperAccess(request, env);
        if (!access.authorized) return jsonError(access.authenticated ? 403 : 401,
          "developer_access_required", "This authentication action is restricted to approved developer accounts.", requestId);
      }
      if (authPath === "/api/auth/request-password-reset" && request.method === "POST" && env.PUBLIC_SIGNUP_ENABLED !== "true") {
        const payload = await request.clone().json().catch(() => null) as Record<string, unknown> | null;
        const email = typeof payload?.email === "string" ? payload.email : "";
        if (!isDeveloperEmail(env, email)) return jsonError(403, "developer_access_required",
          "Only approved developer email addresses can request password resets.", requestId);
      }
    } else if (url.pathname.startsWith("/api/") && !isPublicServiceApi(request)) {
      const access = await getDeveloperAccess(request, env);
      if (!access.authorized) return jsonError(access.authenticated ? 403 : 401,
        "developer_access_required", "The RiftPulse development API is restricted to approved developer accounts.", requestId);
    } else if (!url.pathname.startsWith("/api/")) {
      // The public homepage always stays on the relaunch screen, including for allowlisted
      // developers. The full dashboard has a separate authenticated entry point.
      const isRootOAuthCallback = (normalizedPath === "/" || normalizedPath === "/index.html")
        && url.searchParams.has("state")
        && (url.searchParams.has("code") || url.searchParams.has("error"));
      if ((normalizedPath === "/" || normalizedPath === "/index.html") && !isRootOAuthCallback) {
        return htmlResponse(PRELAUNCH_HTML);
      }
      const access = await getDeveloperAccess(request, env);
      if (!access.authorized) return htmlResponse(PRELAUNCH_HTML);
    }
    }


    // Signed Paddle webhooks and account checkout are handled at the Worker edge.
    const billingResponse = await handleBillingRequest(request, env, requestId);
    if (billingResponse) return billingResponse;

    // Audio settings and R2 objects stay at the Worker edge so binary uploads/downloads
    // never traverse the general Railway API proxy. Every route enforces account/device auth.
    const audioResponse = await handleAudioRequest(request, env, requestId);
    if (audioResponse) return audioResponse;

    // Keep Cloudflare as the browser-facing origin, but run all API logic on Railway.
    // This also keeps Better Auth cookies same-origin for the Cloudflare-hosted UI.
    // Twitch, YouTube, and Kick redirect to the app homepage. Identify the provider
    // using the digest-only, unconsumed OAuth state row; API callback logic still
    // atomically consumes and validates the state before token exchange.
    let rootOAuthProvider: "twitch" | "youtube" | null = null;
    const isRootOAuthCallback = url.pathname === "/"
      && url.searchParams.has("state")
      && (url.searchParams.has("code") || url.searchParams.has("error"));
    if (isRootOAuthCallback && env.DB) {
      const state = url.searchParams.get("state");
      if (state && /^[a-f0-9]{64}$/i.test(state)) {
        try {
          const digest = await digestOAuthState(state);
          const row = await env.DB.prepare(
            "SELECT provider FROM provider_oauth_states WHERE state_digest = ? AND consumed_at IS NULL AND expires_at > ? LIMIT 1",
          ).bind(digest, new Date().toISOString()).first<{ provider: string }>();
          if (row?.provider === "twitch" || row?.provider === "youtube") rootOAuthProvider = row.provider;
        } catch {
          console.error("root_oauth_provider_lookup_failed");
        }
      }
    }

    if (env.RAILWAY_API_URL && (url.pathname.startsWith("/api/") || rootOAuthProvider !== null)) {
      try {
        const upstreamPath = rootOAuthProvider
          ? `/api/v1/providers/${rootOAuthProvider}/callback`
          : url.pathname;
        const upstream = new URL(upstreamPath + url.search, env.RAILWAY_API_URL);
        const headers = new Headers(request.headers);
        headers.delete("host");
        headers.set("x-forwarded-host", url.host);
        headers.set("x-forwarded-proto", url.protocol.replace(":", ""));
        const init: RequestInit & { duplex?: "half" } = {
          method: request.method,
          headers,
          // OAuth callback routes return a browser-facing 302 to the app root.
          // Do not follow it inside the Worker proxy or the SPA will never receive
          // the provider/status query parameters needed to refresh connection state.
          redirect: "manual",
          signal: request.signal,
        };
        // Only attach a streaming body when one actually exists. POST actions
        // such as Twitch OAuth start intentionally send no body; setting duplex
        // without a body can make Request construction fail before proxying.
        if (request.method !== "GET" && request.method !== "HEAD" && request.body !== null) {
          init.body = request.body;
          init.duplex = "half";
        }
        return await fetch(new Request(upstream, init));
      } catch (error) {
        console.error("api_upstream_proxy_failed", error instanceof Error ? error.message : "unknown");
        return jsonError(502, "api_upstream_unavailable", "The RiftPulse API service is temporarily unavailable.", requestId);
      }
    }

    if (url.pathname.startsWith("/api/auth/")) {
      const auth = createAuth(env);
      if (!auth) return jsonError(503, "auth_not_configured", "Local authentication is not configured. Use the local development origin and set the required secrets.", requestId);
      return auth.handler(request);
    }

    if (url.pathname === "/api/v1/onboarding" && (request.method === "GET" || request.method === "POST")) {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Account preference storage is unavailable.", requestId);

      if (request.method === "GET") {
        const now = new Date().toISOString();
        const initialized = await env.DB.prepare(
          "INSERT OR IGNORE INTO account_preferences (account_id, preference_key, value_json, updated_at) VALUES (?, 'onboarding_v1', '{\"completed\":false,\"source\":\"new_account\"}', ?)",
        ).bind(authContext.userId, now).run();
        if (!initialized.success) return jsonError(503, "onboarding_store_unavailable", "Could not initialize your getting-started guide.", requestId);
        const saved = await env.DB.prepare(
          "SELECT value_json FROM account_preferences WHERE account_id = ? AND preference_key = 'onboarding_v1' LIMIT 1",
        ).bind(authContext.userId).first<{ value_json: string }>();
        if (!saved) return jsonError(503, "onboarding_store_unavailable", "Could not load your getting-started guide status.", requestId);
        let value: unknown = {};
        try { value = JSON.parse(saved.value_json); } catch { value = {}; }
        const completed = !!value && typeof value === "object" && !Array.isArray(value)
          && (value as Record<string, unknown>).completed === true;
        return Response.json({ completed }, { headers: JSON_HEADERS });
      }

      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
      if (!body || typeof body !== "object" || Array.isArray(body)
        || Object.keys(body).length !== 1 || typeof (body as Record<string, unknown>).completed !== "boolean") {
        return jsonError(400, "validation_failed", "completed must be a boolean.", requestId);
      }
      const now = new Date().toISOString();
      const valueJson = JSON.stringify({ completed: (body as Record<string, boolean>).completed, updatedAt: now });
      const saved = await env.DB.prepare(
        "INSERT INTO account_preferences (account_id, preference_key, value_json, updated_at) VALUES (?, 'onboarding_v1', ?, ?) ON CONFLICT(account_id, preference_key) DO UPDATE SET value_json = excluded.value_json, updated_at = excluded.updated_at",
      ).bind(authContext.userId, valueJson, now).run();
      if (!saved.success) return jsonError(503, "onboarding_store_unavailable", "Could not save your getting-started guide status.", requestId);
      return Response.json({ completed: (body as Record<string, boolean>).completed, updatedAt: now }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/daily-wheel" && (request.method === "GET" || request.method === "POST")) {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Daily wheel storage is unavailable.", requestId);

      const readSpin = () => env.DB!.prepare(
        "SELECT segment_index AS segmentIndex, prize_key AS prizeKey, prize_label AS prizeLabel, reward_status AS rewardStatus, coupon_code AS couponCode, spun_at_ms AS spunAt, next_spin_at_ms AS nextSpinAt FROM daily_wheel_spins WHERE account_id = ? LIMIT 1",
      ).bind(authContext.userId).first<DailyWheelSpinRow>();

      // Old installs may still have a mystery_preview row created before prize
      // outcomes were persisted. Resolve it on GET as well as POST so the UI can
      // display a real result and expose the retry action.
      const recoverLegacyMysterySpin = async (spin: DailyWheelSpinRow | null): Promise<DailyWheelSpinRow | null> => {
        if (!spin || spin.prizeKey !== "mystery_preview" || spin.rewardStatus !== "none") return spin;
        const recoveredPrize = selectDailyWheelPrize(secureDailyWheelRoll());
        const recovered = await env.DB!.prepare(
          "UPDATE daily_wheel_spins SET prize_key = ?, prize_label = ?, reward_status = ? WHERE account_id = ? AND spun_at_ms = ? AND prize_key = 'mystery_preview' AND reward_status = 'none' RETURNING segment_index AS segmentIndex, prize_key AS prizeKey, prize_label AS prizeLabel, reward_status AS rewardStatus, coupon_code AS couponCode, spun_at_ms AS spunAt, next_spin_at_ms AS nextSpinAt",
        ).bind(recoveredPrize, DAILY_WHEEL_PRIZES[recoveredPrize].label, recoveredPrize === "none" ? "none" : "pending",
          authContext.userId, spin.spunAt).first<DailyWheelSpinRow>();
        if (recovered) {
          console.info("daily_wheel_legacy_spin_recovered", JSON.stringify({ prizeKey: recovered.prizeKey, spunAt: recovered.spunAt }));
          return recovered;
        }
        return (await readSpin()) ?? spin;
      };

      if (request.method === "GET") {
        const spin = await recoverLegacyMysterySpin(await readSpin());
        if (!spin) return Response.json({ spin: null, canSpin: true, serverNow: Date.now() }, { headers: JSON_HEADERS });
        return Response.json({
          spin,
          canSpin: spin.nextSpinAt <= Date.now(),
          serverNow: Date.now(),
        }, { headers: JSON_HEADERS });
      }

      if (!isTrustedMutationOrigin(request, env)) {
        return jsonError(403, "untrusted_origin", "This origin is not allowed to spin the daily wheel.", requestId);
      }

      const spunAt = Date.now();
      const nextSpinAt = spunAt + 24 * 60 * 60 * 1000;

      const issueCoupon = async (currentSpin: DailyWheelSpinRow): Promise<DailyWheelSpinRow> => {
        if (currentSpin.prizeKey === "none" || currentSpin.couponCode) return currentSpin;

        // Only one request may create a coupon for this saved spin at a time.
        // A stale two-minute lease can be retried if a Worker invocation is interrupted.
        const claimed = await env.DB!.prepare(
          "UPDATE daily_wheel_spins SET reward_status = 'creating', coupon_attempt_started_at_ms = ? WHERE account_id = ? AND spun_at_ms = ? AND coupon_code IS NULL AND (reward_status IN ('none', 'pending', 'failed') OR (reward_status = 'creating' AND (coupon_attempt_started_at_ms IS NULL OR coupon_attempt_started_at_ms <= ?))) RETURNING segment_index AS segmentIndex, prize_key AS prizeKey, prize_label AS prizeLabel, reward_status AS rewardStatus, coupon_code AS couponCode, spun_at_ms AS spunAt, next_spin_at_ms AS nextSpinAt",
        ).bind(Date.now(), authContext.userId, currentSpin.spunAt, Date.now() - 120_000).first<DailyWheelSpinRow>();

        if (!claimed) return (await readSpin()) ?? currentSpin;

        const discount = await createDailyWheelDiscount(env, authContext.userId, claimed);
        if (!discount) {
          await env.DB!.prepare(
            "UPDATE daily_wheel_spins SET reward_status = 'failed', coupon_attempt_started_at_ms = NULL WHERE account_id = ? AND spun_at_ms = ? AND reward_status = 'creating' AND coupon_code IS NULL",
          ).bind(authContext.userId, claimed.spunAt).run();
          return (await readSpin()) ?? { ...claimed, rewardStatus: "failed" };
        }

        try {
          const saved = await env.DB!.prepare(
            "UPDATE daily_wheel_spins SET paddle_discount_id = ?, coupon_code = ?, reward_status = 'issued', coupon_attempt_started_at_ms = NULL WHERE account_id = ? AND spun_at_ms = ? AND reward_status = 'creating' AND coupon_code IS NULL",
          ).bind(discount.id, discount.code, authContext.userId, claimed.spunAt).run();
          if (!saved.success || (typeof saved.meta?.changes === "number" && saved.meta.changes < 1)) {
            console.error("daily_wheel_coupon_persist_failed", JSON.stringify({ prizeKey: claimed.prizeKey, spunAt: claimed.spunAt }));
            return { ...claimed, rewardStatus: "issued", couponCode: discount.code };
          }
        } catch {
          // The just-created code is still returned to the authenticated winner once.
          console.error("daily_wheel_coupon_persist_failed", JSON.stringify({ prizeKey: claimed.prizeKey, spunAt: claimed.spunAt }));
          return { ...claimed, rewardStatus: "issued", couponCode: discount.code };
        }
        return (await readSpin()) ?? { ...claimed, rewardStatus: "issued", couponCode: discount.code };
      };

      let existing = await recoverLegacyMysterySpin(await readSpin());

      if (existing && existing.prizeKey !== "none" && !existing.couponCode
        && ["none", "pending", "failed", "creating"].includes(existing.rewardStatus)) {
        const resolved = await issueCoupon(existing);
        // The spin itself is already saved. Coupon delivery is a separate,
        // retryable step, so a Paddle outage must not make the saved result look
        // like a failed spin to the client.
        const status = resolved.rewardStatus === "creating" ? 202 : 200;
        return Response.json({
          canSpin: resolved.nextSpinAt <= Date.now(),
          spin: resolved,
          message: resolved.couponCode ? (resolved.nextSpinAt <= Date.now()
            ? "Your saved reward code is ready. Your wheel is available for a new spin."
            : "Your Paddle reward code is ready.")
            : resolved.rewardStatus === "creating" ? "Your reward code is still being created."
              : "Your prize is saved, but Paddle could not create the reward code. Please retry.",
          serverNow: Date.now(),
        }, { status, headers: JSON_HEADERS });
      }
      if (existing && existing.nextSpinAt > spunAt) {
        return Response.json({
          canSpin: false,
          spin: existing,
          message: "Your daily spin has already been used.",
          serverNow: Date.now(),
        }, { status: 429, headers: JSON_HEADERS });
      }

      const prizeKey = selectDailyWheelPrize(secureDailyWheelRoll());
      const prizeLabel = DAILY_WHEEL_PRIZES[prizeKey].label;
      const rewardStatus = prizeKey === "none" ? "none" : "pending";
      // One byte selects one of eight visually identical mystery sectors (256 is divisible by 8).
      const segmentIndex = crypto.getRandomValues(new Uint8Array(1))[0] % 8;
      const spin = await env.DB.prepare(
        "INSERT INTO daily_wheel_spins (account_id, segment_index, prize_key, prize_label, reward_status, paddle_discount_id, coupon_code, coupon_attempt_started_at_ms, spun_at_ms, next_spin_at_ms) VALUES (?, ?, ?, ?, ?, NULL, NULL, NULL, ?, ?) ON CONFLICT(account_id) DO UPDATE SET segment_index = excluded.segment_index, prize_key = excluded.prize_key, prize_label = excluded.prize_label, reward_status = excluded.reward_status, paddle_discount_id = NULL, coupon_code = NULL, coupon_attempt_started_at_ms = NULL, spun_at_ms = excluded.spun_at_ms, next_spin_at_ms = excluded.next_spin_at_ms WHERE daily_wheel_spins.next_spin_at_ms <= excluded.spun_at_ms RETURNING segment_index AS segmentIndex, prize_key AS prizeKey, prize_label AS prizeLabel, reward_status AS rewardStatus, coupon_code AS couponCode, spun_at_ms AS spunAt, next_spin_at_ms AS nextSpinAt",
      ).bind(authContext.userId, segmentIndex, prizeKey, prizeLabel, rewardStatus, spunAt, nextSpinAt).first<DailyWheelSpinRow>();

      if (!spin) {
        const current = await readSpin();
        if (!current) return jsonError(503, "daily_wheel_store_unavailable", "Could not save your daily spin.", requestId);
        return Response.json({
          canSpin: false,
          spin: current,
          message: "Your daily spin has already been used.",
          serverNow: Date.now(),
        }, { status: 429, headers: JSON_HEADERS });
      }

      const resolvedSpin = spin.prizeKey === "none" ? spin : await issueCoupon(spin);
      const message = resolvedSpin.prizeKey === "none" ? "No prize this time. Your next spin is available in 24 hours."
        : resolvedSpin.couponCode ? "You won " + resolvedSpin.prizeLabel + "! Your Paddle coupon code is ready."
          : resolvedSpin.rewardStatus === "creating" ? "You won " + resolvedSpin.prizeLabel + "! Paddle is creating your coupon code."
            : "You won " + resolvedSpin.prizeLabel + "! Your prize is saved. Retry coupon delivery below.";
      return Response.json({
        canSpin: false,
        spin: resolvedSpin,
        message,
        serverNow: Date.now(),
      }, { status: 201, headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/updates" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Release history storage is unavailable.", requestId);
      const result = await env.DB.prepare(
        "SELECT u.id, u.title, u.category, u.version, u.summary, u.changes_json AS changesJson, u.published_at AS publishedAt, CASE WHEN r.update_id IS NULL THEN 0 ELSE 1 END AS isRead FROM release_updates u LEFT JOIN release_update_reads r ON r.update_id = u.id AND r.account_id = ? ORDER BY u.published_at DESC, u.id DESC LIMIT 50",
      ).bind(authContext.userId).all<{
        id: string; title: string; category: "website" | "mod" | "both"; version: string | null;
        summary: string; changesJson: string; publishedAt: string; isRead: number;
      }>();
      if (!result.success) return jsonError(503, "updates_store_unavailable", "Could not load release history.", requestId);
      const updates = (result.results ?? []).map(row => {
        let changes: unknown = [];
        try { changes = JSON.parse(row.changesJson); } catch { changes = []; }
        return {
          id: row.id, title: row.title, category: row.category, version: row.version,
          summary: row.summary,
          changes: Array.isArray(changes) ? changes.filter((item): item is string => typeof item === "string").slice(0, 12) : [],
          publishedAt: row.publishedAt, isRead: row.isRead === 1,
        };
      });
      return Response.json({ updates }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/updates/read" && request.method === "POST") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "This origin is not allowed to mark release notes as read.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Release history storage is unavailable.", requestId);
      const now = new Date().toISOString();
      const result = await env.DB.prepare(
        "INSERT OR IGNORE INTO release_update_reads (account_id, update_id, read_at) SELECT ?, id, ? FROM release_updates",
      ).bind(authContext.userId, now).run();
      if (!result.success) return jsonError(503, "updates_store_unavailable", "Could not save release history read state.", requestId);
      return Response.json({ ok: true, readAt: now }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/health" && request.method === "GET") {
      return Response.json({
        service: "riftpulse-api", status: "ok", version: VERSION, apiVersion: API_VERSION,
      }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/version" && request.method === "GET") {
      return Response.json({
        service: "riftpulse-api", version: VERSION, apiVersion: API_VERSION, modules: SUPPORTED_MODULES,
      }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/device/disconnect" && request.method === "POST") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      const bearer = request.headers.get("authorization") ?? "";
      const credential = bearer.substring(7).toLowerCase();
      const digestBytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
      const digest = Array.from(new Uint8Array(digestBytes), byte => byte.toString(16).padStart(2, "0")).join("");
      const device = await env.DB!.prepare(
        "SELECT id FROM devices WHERE account_id = ? AND credential_digest = ? AND revoked_at IS NULL LIMIT 1",
      ).bind(authContext.userId, digest).first<{ id: string }>();
      if (!device) return jsonError(404, "device_not_found", "This installation is no longer linked.", requestId);
      const revokedAt = new Date().toISOString();
      const results = await env.DB!.batch([
        env.DB!.prepare("UPDATE devices SET revoked_at = ? WHERE id = ? AND account_id = ? AND revoked_at IS NULL")
          .bind(revokedAt, device.id, authContext.userId),
        env.DB!.prepare("UPDATE pairing_challenges SET status = 'revoked', code_digest = NULL WHERE device_id = ? AND claimed_account_id = ? AND status = 'claimed'")
          .bind(device.id, authContext.userId),
      ]);
      if (!results[0]?.success || (results[0]?.meta?.changes ?? 0) !== 1) {
        return jsonError(503, "device_disconnect_failed", "Could not disconnect this installation. Try again.", requestId);
      }
      return Response.json({ status: "disconnected" }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/device/settings/modules" && request.method === "GET") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      const now = new Date().toISOString();
      const defaults = await env.DB!.batch(SUPPORTED_MODULES.map(moduleKey => env.DB!.prepare(
        "INSERT OR IGNORE INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, ?, 1, '{}', ?)",
      ).bind(crypto.randomUUID(), authContext.userId, moduleKey, now)));
      if (defaults.some(result => !result.success)) return jsonError(503, "settings_store_unavailable", "Could not initialize module settings.", requestId);
      const rows = await env.DB!.prepare(
        "SELECT module_key, enabled, settings_json, updated_at FROM module_settings WHERE account_id = ?",
      ).bind(authContext.userId).all<{ module_key: string; enabled: number; settings_json: string; updated_at: string }>();
      if (!rows.success) return jsonError(503, "settings_store_unavailable", "Could not load module settings.", requestId);
      const modules: Record<string, { enabled: boolean; settings: unknown; updatedAt: string | null }> = {};
      for (const key of SUPPORTED_MODULES) modules[key] = { enabled: true, settings: {}, updatedAt: null };
      for (const row of rows.results ?? []) {
        if (!SUPPORTED_MODULES.includes(row.module_key as typeof SUPPORTED_MODULES[number])) continue;
        let settings: unknown = {};
        try { settings = JSON.parse(row.settings_json); } catch { settings = {}; }
        modules[row.module_key] = { enabled: row.enabled === 1, settings, updatedAt: row.updated_at };
      }
      return Response.json({ modules }, { headers: JSON_HEADERS });
    }

    const deviceModuleSettingsMatch = url.pathname.match(/^\/api\/v1\/device\/settings\/modules\/(chat|bsr-song-request|tts-sound-alerts)$/);
    if (deviceModuleSettingsMatch && (request.method === "PATCH" || request.method === "GET")) {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      let value: Record<string, unknown>;
      if (request.method === "GET") {
        // Unity's Quest runtime has the request body upload class stripped. A device-authenticated
        // header update keeps module toggles functional without putting credentials in the URL.
        const enabledHeader = request.headers.get("x-riftpulse-enabled");
        if (enabledHeader !== "true" && enabledHeader !== "false") {
          return jsonError(400, "validation_failed", "X-RiftPulse-Enabled must be true or false.", requestId);
        }
        value = { enabled: enabledHeader === "true" };
      } else {
        if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
        let body: unknown;
        try { body = await readJson(request); }
        catch (error) {
          const message = error instanceof Error ? error.message : "invalid_json";
          return message === "body_too_large" ? jsonError(413, "body_too_large", "Request body exceeds 4 KiB.", requestId)
            : jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId);
        }
        if (!body || typeof body !== "object" || Array.isArray(body)) return jsonError(400, "validation_failed", "Settings body must be an object.", requestId);
        value = body as Record<string, unknown>;
      }
      if (Object.keys(value).some(key => key !== "enabled" && key !== "settings")) return jsonError(400, "validation_failed", "Only enabled and settings can be changed.", requestId);
      if (value.enabled !== undefined && typeof value.enabled !== "boolean") return jsonError(400, "validation_failed", "enabled must be a boolean.", requestId);
      if (value.settings !== undefined && (!value.settings || typeof value.settings !== "object" || Array.isArray(value.settings))) return jsonError(400, "validation_failed", "settings must be a JSON object.", requestId);
      const moduleKey = deviceModuleSettingsMatch[1];
      const now = new Date().toISOString();
      const initialized = await env.DB!.prepare(
        "INSERT OR IGNORE INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, ?, 1, '{}', ?)",
      ).bind(crypto.randomUUID(), authContext.userId, moduleKey, now).run();
      if (!initialized.success) return jsonError(503, "settings_store_unavailable", "Could not initialize module settings.", requestId);
      const current = await env.DB!.prepare("SELECT enabled, settings_json FROM module_settings WHERE account_id = ? AND module_key = ? LIMIT 1")
        .bind(authContext.userId, moduleKey).first<{ enabled: number; settings_json: string }>();
      if (!current) return jsonError(503, "settings_store_unavailable", "Could not load module settings.", requestId);
      const enabled = value.enabled === undefined ? current.enabled : value.enabled ? 1 : 0;
      let nextSettings = current.settings_json;
      if (value.settings !== undefined) {
        let previousSettings: Record<string, unknown> = {};
        try {
          const parsed = JSON.parse(current.settings_json) as unknown;
          if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) {
            previousSettings = parsed as Record<string, unknown>;
          }
        } catch { previousSettings = {}; }
        nextSettings = JSON.stringify({ ...previousSettings, ...(value.settings as Record<string, unknown>) });
        if (nextSettings.length > 3072) {
          return jsonError(413, "settings_too_large", "Merged settings JSON exceeds 3 KiB.", requestId);
        }
      }
      const updated = await env.DB!.prepare("UPDATE module_settings SET enabled = ?, settings_json = ?, updated_at = ? WHERE account_id = ? AND module_key = ?")
        .bind(enabled, nextSettings, now, authContext.userId, moduleKey).run();
      if (!updated.success) return jsonError(503, "settings_store_unavailable", "Could not save module settings.", requestId);
      let settings: unknown = {};
      try { settings = JSON.parse(nextSettings); } catch { settings = {}; }
      return Response.json({ moduleKey, enabled: enabled === 1, settings, updatedAt: now }, { headers: JSON_HEADERS });
    }


    if (url.pathname === "/api/v1/device/song-requests" && request.method === "GET") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      const [setting, queue, history, blocklist] = await Promise.all([
        env.DB.prepare("SELECT enabled, settings_json AS settingsJson FROM module_settings WHERE account_id = ? AND module_key = 'bsr-song-request' LIMIT 1")
          .bind(authContext.userId).first<{ enabled: number; settingsJson: string }>(),
        listSongRequestQueue(env.DB, authContext.userId),
        listSongRequestHistory(env.DB, authContext.userId),
        listSongRequestBlocklist(env.DB, authContext.userId),
      ]);
      if (!queue.success || !history.success || !blocklist.success) {
        return jsonError(503, "song_request_store_unavailable", "Could not load the song-request queue and history.", requestId);
      }
      let settings: Record<string, unknown> = {};
      try {
        const parsed = setting?.settingsJson ? JSON.parse(setting.settingsJson) as unknown : {};
        if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) settings = parsed as Record<string, unknown>;
      } catch { settings = {}; }
      return Response.json({
        enabled: setting ? setting.enabled === 1 : true,
        settings: {
          command: typeof settings.command === "string" ? settings.command : "!BSR",
          requesterCooldownSeconds: typeof settings.requesterCooldownSeconds === "number"
            ? Math.max(0, Math.min(30, settings.requesterCooldownSeconds)) : 30,
          queueLimit: typeof settings.queueLimit === "number"
            ? Math.max(1, Math.min(10, settings.queueLimit)) : 10,
          queueOpen: settings.queueOpen !== false,
        },
        requests: queue.results ?? [],
        history: history.results ?? [],
        blocklist: blocklist.results ?? [],
      }, { headers: JSON_HEADERS });
    }

    // Device-authenticated feed for the native PCVR and Quest world-space chat panel.
    // The browser route remains account-session authenticated; game builds never need
    // a browser cookie or an account secret to read their own feed.
    if ((url.pathname === "/api/v1/device/chat/panel" || url.pathname === "/api/v1/device/chat/messages") && request.method === "GET") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Chat storage is not configured.", requestId);
      // Show ordinary chat first, then supported stream events. Rank the two
      // sources independently so bursts of follows/gifts/likes cannot push all
      // actual chat messages out of the small floating panel.
      // The first poll establishes a server-clock session boundary. Never trust a
      // headset/PC clock for this cutoff: clock skew can either replay old history
      // or filter out every new message. Clients reuse this server-issued timestamp.
      const requestedSessionStart = url.searchParams.get("sessionStartedAt");
      const parsedSessionStart = requestedSessionStart ? Date.parse(requestedSessionStart) : Number.NaN;
      const sessionStart = Number.isFinite(parsedSessionStart)
        ? new Date(parsedSessionStart).toISOString() : new Date().toISOString();
      const feedSql = "SELECT * FROM (SELECT id, provider, channel_name AS channelName, sender_name AS senderName, text, received_at AS receivedAt, NULL AS eventKind, badges_json AS badgesJson FROM chat_messages WHERE account_id = ? AND received_at >= ? UNION ALL SELECT id, provider, channel_name AS channelName, COALESCE(actor_name, 'Stream event') AS senderName, CASE kind WHEN 'follow' THEN 'followed the channel' WHEN 'subscription' THEN 'subscribed' WHEN 'gift' THEN 'sent ' || COALESCE(CASE WHEN quantity IS NOT NULL THEN CAST(quantity AS TEXT) || ' x ' ELSE '' END, '') || COALESCE(item_name, 'a gift') WHEN 'bits' THEN 'cheered ' || COALESCE(CAST(amount AS TEXT), '') || ' Bits' WHEN 'super_chat' THEN 'sent a Super Chat' WHEN 'donation' THEN 'donated ' || COALESCE(currency, '') || COALESCE(CAST(amount AS TEXT), '') WHEN 'like' THEN 'liked the stream' WHEN 'share' THEN 'shared the stream' WHEN 'member_join' THEN 'joined the stream' WHEN 'viewer_count' THEN 'Viewer count: ' || COALESCE(CAST(quantity AS TEXT), 'unknown') ELSE kind END || CASE WHEN message IS NOT NULL THEN ': ' || message ELSE '' END AS text, received_at AS receivedAt, kind AS eventKind, '{}' AS badgesJson FROM provider_events WHERE account_id = ? AND kind != 'viewer_count' AND received_at >= ?) ORDER BY receivedAt DESC LIMIT 100";
      const feed = await env.DB.prepare(feedSql)
        .bind(authContext.userId, sessionStart, authContext.userId, sessionStart).all<{
        id: string; provider: string; channelName: string; senderName: string; text: string; receivedAt: string;
        eventKind: string | null; badgesJson: string;
      }>();
      if (!feed.success) return jsonError(503, "chat_store_unavailable", "Could not load the in-game chat feed.", requestId);

      // Keep provider health independent from chat-recency lookups. A correlated
      // MAX() subquery against chat_messages triggered intermittent D1 HTTP 500s.
      const healthRows = await env.DB.prepare(
        "SELECT provider, status, viewer_count AS viewerCount, observed_at AS observedAt, viewer_count_observed_at AS viewerCountObservedAt, detail_code AS detailCode FROM integration_health WHERE account_id = ?",
      ).bind(authContext.userId).all<{
        provider: string; status: string; viewerCount: number | null; observedAt: string;
        viewerCountObservedAt: string | null; detailCode: string | null;
      }>();
      if (!healthRows.success) return jsonError(503, "integration_health_unavailable", "Could not load provider viewer counts.", requestId);
      const chatSetting = await env.DB.prepare(
        "SELECT enabled FROM module_settings WHERE account_id = ? AND module_key = 'chat' LIMIT 1",
      ).bind(authContext.userId).first<{ enabled: number }>();
      const chatEnabled = chatSetting ? chatSetting.enabled === 1 : true;
      const audioSetting = await env.DB.prepare(
        "SELECT enabled FROM module_settings WHERE account_id = ? AND module_key = 'tts-sound-alerts' LIMIT 1",
      ).bind(authContext.userId).first<{ enabled: number }>();
      const audioEnabled = audioSetting ? audioSetting.enabled === 1 : true;
      const byProvider = new Map((healthRows.results ?? []).map(row => [row.provider, row]));
      const now = new Date();
      const providerHealth: ProviderHealthSnapshot[] = PROVIDERS.map(provider => {
        const row = byProvider.get(provider);
        if (!row) return emptyProviderHealth(provider, now);
        const state = row.status === "healthy" ? "connected"
          : row.status === "degraded" ? "degraded"
          : row.status === "disconnected" ? "disconnected" : "error";
        return {
          provider, state, observedAt: row.observedAt, lastMessageAt: null,
          viewerCount: row.viewerCount, viewerCountObservedAt: row.viewerCountObservedAt,
          detailCode: row.detailCode, unofficial: provider === "tiktok",
        };
      });
      // Query order is newest chat first, followed by supported event rows;
      // preserve that order so actual chat remains visible at the top of the panel.
      const messages = (chatEnabled || audioEnabled) ? (feed.results ?? []).map(row => {
        let flags: Record<string, unknown> = {};
        try {
          const parsed = JSON.parse(row.badgesJson) as unknown;
          if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) {
            flags = parsed as Record<string, unknown>;
          }
        } catch { flags = {}; }
        const badges = {
          moderator: flags.moderator === true,
          subscriber: flags.subscriber === true,
          verified: flags.verified === true,
        };
        return { ...row, displayName: row.senderName, badges, moderator: badges.moderator };
      }) : [];
      if (url.pathname === "/api/v1/device/chat/messages") {
        return Response.json({ sessionStartedAt: sessionStart, messages }, { headers: JSON_HEADERS });
      }
      return Response.json({
        chatEnabled,
        sessionStartedAt: sessionStart,
        messages,
        viewers: aggregateViewerCounts(providerHealth, now),
        providers: providerHealth.map(item => ({ provider: item.provider, state: item.state })),
      }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/settings/modules" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Database binding is not configured.", requestId);
      const now = new Date().toISOString();
      const defaults = await env.DB.batch(SUPPORTED_MODULES.map(moduleKey => env.DB!.prepare(
        "INSERT OR IGNORE INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, ?, 1, '{}', ?)",
      ).bind(crypto.randomUUID(), authContext.userId, moduleKey, now)));
      if (defaults.some(result => !result.success)) return jsonError(503, "settings_store_unavailable", "Could not initialize module settings.", requestId);
      const rows = await env.DB.prepare(
        "SELECT module_key, enabled, settings_json, updated_at FROM module_settings WHERE account_id = ?",
      ).bind(authContext.userId).all<{ module_key: string; enabled: number; settings_json: string; updated_at: string }>();
      if (!rows.success) return jsonError(503, "settings_store_unavailable", "Could not load module settings.", requestId);
      const modules: Record<string, { enabled: boolean; settings: unknown; updatedAt: string | null }> = {};
      for (const moduleKey of SUPPORTED_MODULES) modules[moduleKey] = { enabled: true, settings: {}, updatedAt: null };
      for (const row of rows.results ?? []) {
        if (!SUPPORTED_MODULES.includes(row.module_key as typeof SUPPORTED_MODULES[number])) continue;
        let settings: unknown = {};
        try { settings = JSON.parse(row.settings_json); } catch { settings = {}; }
        modules[row.module_key] = { enabled: row.enabled === 1, settings, updatedAt: row.updated_at };
      }
      return Response.json({ modules }, { headers: JSON_HEADERS });
    }

    const moduleSettingsMatch = url.pathname.match(/^\/api\/v1\/settings\/modules\/(chat|bsr-song-request|tts-sound-alerts)$/);
    if (moduleSettingsMatch && request.method === "PATCH") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Database binding is not configured.", requestId);
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch (error) {
        const message = error instanceof Error ? error.message : "invalid_json";
        return message === "body_too_large"
          ? jsonError(413, "body_too_large", "Request body exceeds 4 KiB.", requestId)
          : jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId);
      }
      if (!body || typeof body !== "object" || Array.isArray(body)) return jsonError(400, "validation_failed", "Settings body must be an object.", requestId);
      const value = body as Record<string, unknown>;
      if (Object.keys(value).some(key => key !== "enabled" && key !== "settings")) return jsonError(400, "validation_failed", "Only enabled and settings can be changed.", requestId);
      if (value.enabled !== undefined && typeof value.enabled !== "boolean") return jsonError(400, "validation_failed", "enabled must be a boolean.", requestId);
      if (value.settings !== undefined && (!value.settings || typeof value.settings !== "object" || Array.isArray(value.settings))) {
        return jsonError(400, "validation_failed", "settings must be a JSON object.", requestId);
      }
      const moduleKey = moduleSettingsMatch[1];
      let incomingSettings: Record<string, unknown> | undefined;
      if (value.settings !== undefined) {
        incomingSettings = { ...(value.settings as Record<string, unknown>) };
        if (moduleKey === "bsr-song-request") {
          if (Object.keys(incomingSettings).some(key =>
            key !== "command" && key !== "requesterCooldownSeconds" && key !== "queueLimit")) {
            return jsonError(400, "validation_failed", "Only command, requesterCooldownSeconds, and queueLimit can be changed from the website.", requestId);
          }
          if (incomingSettings.command !== undefined) {
            if (typeof incomingSettings.command !== "string" || !/^![a-z0-9_-]{1,19}$/i.test(incomingSettings.command.trim())) {
              return jsonError(400, "invalid_bsr_command", "Use ! followed by 1–19 letters, numbers, underscores, or hyphens.", requestId);
            }
            incomingSettings.command = incomingSettings.command.trim();
          }
          if (incomingSettings.requesterCooldownSeconds !== undefined) {
            if (typeof incomingSettings.requesterCooldownSeconds !== "number" || !Number.isFinite(incomingSettings.requesterCooldownSeconds)) {
              return jsonError(400, "invalid_bsr_cooldown", "Requester cooldown must be a number from 0 to 30 seconds.", requestId);
            }
            incomingSettings.requesterCooldownSeconds = Math.max(0, Math.min(30, Math.floor(incomingSettings.requesterCooldownSeconds)));
          }
          if (incomingSettings.queueLimit !== undefined) {
            if (typeof incomingSettings.queueLimit !== "number" || !Number.isFinite(incomingSettings.queueLimit)) {
              return jsonError(400, "invalid_bsr_queue_limit", "Each viewer song limit must be a number from 1 to 10.", requestId);
            }
            incomingSettings.queueLimit = Math.max(1, Math.min(10, Math.floor(incomingSettings.queueLimit)));
          }
        }
      }
      const now = new Date().toISOString();
      const inserted = await env.DB.prepare(
        "INSERT OR IGNORE INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, ?, 1, '{}', ?)",
      ).bind(crypto.randomUUID(), authContext.userId, moduleKey, now).run();
      if (!inserted.success) return jsonError(503, "settings_store_unavailable", "Could not initialize module settings.", requestId);
      const current = await env.DB.prepare(
        "SELECT enabled, settings_json FROM module_settings WHERE account_id = ? AND module_key = ? LIMIT 1",
      ).bind(authContext.userId, moduleKey).first<{ enabled: number; settings_json: string }>();
      if (!current) return jsonError(503, "settings_store_unavailable", "Could not load module settings.", requestId);
      const enabled = value.enabled === undefined ? current.enabled : value.enabled ? 1 : 0;
      let nextSettings = current.settings_json;
      if (incomingSettings !== undefined) {
        let previousSettings: Record<string, unknown> = {};
        try {
          const parsed = JSON.parse(current.settings_json) as unknown;
          if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) {
            previousSettings = parsed as Record<string, unknown>;
          }
        } catch { previousSettings = {}; }
        nextSettings = JSON.stringify({ ...previousSettings, ...incomingSettings });
        if (nextSettings.length > 3072) {
          return jsonError(413, "settings_too_large", "Merged settings JSON exceeds 3 KiB.", requestId);
        }
      }
      const updated = await env.DB.prepare(
        "UPDATE module_settings SET enabled = ?, settings_json = ?, updated_at = ? WHERE account_id = ? AND module_key = ?",
      ).bind(enabled, nextSettings, now, authContext.userId, moduleKey).run();
      if (!updated.success) return jsonError(503, "settings_store_unavailable", "Could not save module settings.", requestId);
      let settings: unknown = {};
      try { settings = JSON.parse(nextSettings); } catch { settings = {}; }
      return Response.json({ moduleKey, enabled: enabled === 1, settings, updatedAt: now }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/providers/tiktok/settings" && (request.method === "GET" || request.method === "PUT")) {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "TikTok settings storage is not configured.", requestId);
      if (request.method === "PUT") {
        if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
        let body: unknown;
        try { body = await request.json(); } catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
        if (!body || typeof body !== "object" || Array.isArray(body) || typeof (body as Record<string, unknown>).username !== "string") {
          return jsonError(400, "invalid_tiktok_username", "Enter a public TikTok username.", requestId);
        }
        const username = ((body as Record<string, unknown>).username as string).trim().replace(/^@/, "");
        if (username.length > 24 || (username !== "" && !/^[A-Za-z0-9._]{2,24}$/.test(username))) {
          return jsonError(400, "invalid_tiktok_username", "Enter the username only (2–24 letters, numbers, dots, or underscores); do not paste a URL.", requestId);
        }
        const now = new Date().toISOString();
        const saved = await env.DB.prepare(
          "INSERT INTO provider_settings (account_id, provider, settings_json, updated_at) VALUES (?, 'tiktok', ?, ?) ON CONFLICT(account_id, provider) DO UPDATE SET settings_json = excluded.settings_json, updated_at = excluded.updated_at",
        ).bind(authContext.userId, JSON.stringify({ username }), now).run();
        if (!saved.success) return jsonError(503, "tiktok_settings_store_unavailable", "Could not save TikTok settings.", requestId);
        return Response.json({ accountId: authContext.userId, username, saved: true, updatedAt: now }, { headers: JSON_HEADERS });
      }
      const row = await env.DB.prepare(
        "SELECT settings_json AS settingsJson, updated_at AS updatedAt FROM provider_settings WHERE account_id = ? AND provider = 'tiktok' LIMIT 1",
      ).bind(authContext.userId).first<{ settingsJson: string; updatedAt: string }>();
      let username = "";
      try {
        const settings = row ? JSON.parse(row.settingsJson) as Record<string, unknown> : {};
        if (typeof settings.username === "string") username = settings.username;
      } catch { /* treat malformed settings as empty */ }
      return Response.json({ accountId: authContext.userId, username, saved: !!row, updatedAt: row?.updatedAt ?? null }, { headers: JSON_HEADERS });
    }
    if (url.pathname === "/api/v1/providers/tiktok/reconnect" && request.method === "POST") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB || !env.TIKTOK_CONNECTOR_INGEST_SECRET) {
        return jsonError(503, "tiktok_connector_not_configured", "TikTok connector is not configured.", requestId);
      }
      const row = await env.DB.prepare(
        "SELECT settings_json AS settingsJson FROM provider_settings WHERE account_id = ? AND provider = 'tiktok' LIMIT 1",
      ).bind(authContext.userId).first<{ settingsJson: string }>();
      let username = "";
      try {
        const settings = row ? JSON.parse(row.settingsJson) as Record<string, unknown> : {};
        username = typeof settings.username === "string" ? settings.username.trim().replace(/^@/, "") : "";
      } catch { username = ""; }
      if (!/^[A-Za-z0-9._]{2,24}$/.test(username)) {
        return jsonError(409, "tiktok_username_required", "Save a TikTok LIVE username before reconnecting.", requestId);
      }
      if (!env.TIKTOK_RECONNECT) return jsonError(503, "tiktok_reconnect_unavailable", "The TikTok bridge control is not available on this API host.", requestId);
      try {
        const accepted = await env.TIKTOK_RECONNECT(authContext.userId);
        if (!accepted) return jsonError(409, "tiktok_runner_not_found", "The TikTok connector is starting. Try again in a moment.", requestId);
        return Response.json({ status: "connecting", username }, { headers: JSON_HEADERS });
      } catch {
        return jsonError(502, "tiktok_reconnect_failed", "The TikTok connector could not be restarted.", requestId);
      }
    }
    if (url.pathname === "/api/v1/internal/tiktok/accounts" && request.method === "GET") {
      if (!env.DB || !env.TIKTOK_CONNECTOR_INGEST_SECRET) {
        return jsonError(503, "tiktok_connector_not_configured", "TikTok connector is not configured.", requestId);
      }
      const authorization = request.headers.get("authorization") ?? "";
      if (authorization !== "Bearer " + env.TIKTOK_CONNECTOR_INGEST_SECRET) {
        return jsonError(401, "internal_auth_required", "Connector authentication is required.", requestId);
      }
      const rows = await env.DB.prepare(
        "SELECT ps.account_id AS accountId, ps.settings_json AS settingsJson FROM provider_settings ps INNER JOIN accounts a ON a.id = ps.account_id WHERE ps.provider = 'tiktok' ORDER BY ps.updated_at DESC LIMIT 200",
      ).all<{ accountId: string; settingsJson: string }>();
      if (!rows.success) return jsonError(503, "tiktok_accounts_unavailable", "Could not load TikTok account settings.", requestId);
      const accounts: Array<{ accountId: string; username: string }> = [];
      for (const row of rows.results ?? []) {
        try {
          const settings = JSON.parse(row.settingsJson) as Record<string, unknown>;
          const username = typeof settings.username === "string" ? settings.username.trim().replace(/^@/, "") : "";
          if (username && /^[A-Za-z0-9._]{2,24}$/.test(username)) accounts.push({ accountId: row.accountId, username });
        } catch { /* Skip malformed settings safely. */ }
      }
      return Response.json({ accounts: accounts.slice(0, 50) }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/internal/tiktok/status" && request.method === "POST") {
      if (!env.DB || !env.TIKTOK_CONNECTOR_INGEST_SECRET) return jsonError(503, "tiktok_connector_not_configured", "TikTok connector is not configured.", requestId);
      if ((request.headers.get("authorization") ?? "") !== "Bearer " + env.TIKTOK_CONNECTOR_INGEST_SECRET) {
        return jsonError(401, "internal_auth_required", "Connector authentication is required.", requestId);
      }
      let body: unknown;
      try { body = await request.json(); } catch { return jsonError(400, "invalid_json", "Status payload must be valid JSON.", requestId); }
      if (!body || typeof body !== "object" || Array.isArray(body)) return jsonError(400, "invalid_status_payload", "Status payload must be an object.", requestId);
      const value = body as Record<string, unknown>;
      if (typeof value.accountId !== "string" || !value.accountId || typeof value.username !== "string"
        || !["connected", "disconnected", "error"].includes(String(value.status))
        || (value.channelId !== undefined && (typeof value.channelId !== "string" || value.channelId.length > 128))) {
        return jsonError(400, "invalid_status_payload", "Account, username, and supported status are required.", requestId);
      }
      const account = await env.DB.prepare("SELECT id FROM accounts WHERE id = ? LIMIT 1").bind(value.accountId).first<{ id: string }>();
      if (!account) return jsonError(404, "connector_account_not_found", "The target RiftPulse account does not exist.", requestId);
      const configured = await env.DB.prepare("SELECT settings_json AS settingsJson FROM provider_settings WHERE account_id = ? AND provider = 'tiktok' LIMIT 1").bind(value.accountId).first<{ settingsJson: string }>();
      let username = "";
      try { const settings = configured ? JSON.parse(configured.settingsJson) as Record<string, unknown> : {}; username = typeof settings.username === "string" ? settings.username.trim().replace(/^@/, "") : ""; } catch { username = ""; }
      const requestedUsername = value.username.trim().replace(/^@/, "");
      if (value.status !== "disconnected" && (!username || username.toLowerCase() !== requestedUsername.toLowerCase())) {
        return jsonError(403, "tiktok_account_binding_mismatch", "The status does not match the configured TikTok username.", requestId);
      }
      const now = new Date().toISOString();
      const isConnected = value.status === "connected";
      const connection = await env.DB.prepare(
        "INSERT INTO provider_connections (id, account_id, provider, external_account_id, display_name, status, connected_at, updated_at) VALUES (?, ?, 'tiktok', ?, ?, ?, ?, ?) ON CONFLICT(account_id, provider) DO UPDATE SET external_account_id = CASE WHEN excluded.status = 'connected' THEN excluded.external_account_id ELSE provider_connections.external_account_id END, display_name = excluded.display_name, status = excluded.status, connected_at = CASE WHEN excluded.status = 'connected' THEN COALESCE(provider_connections.connected_at, excluded.connected_at) ELSE provider_connections.connected_at END, updated_at = excluded.updated_at WHERE provider_connections.status <> excluded.status OR provider_connections.display_name IS NOT excluded.display_name OR (excluded.status = 'connected' AND provider_connections.external_account_id IS NOT excluded.external_account_id)",
      ).bind(crypto.randomUUID(), value.accountId, typeof value.channelId === "string" ? value.channelId : null, requestedUsername, isConnected ? "connected" : value.status === "error" ? "error" : "disconnected", isConnected ? now : null, now).run();
      if (!connection.success) return jsonError(503, "provider_connection_store_unavailable", "Could not update TikTok connection status.", requestId);
      const healthStatus = isConnected ? "healthy" : value.status === "error" ? "error" : "disconnected";
      const detail = isConnected ? null : value.status === "error" ? "connector_error" : "tiktok_stream_offline";
      const health = await env.DB.prepare(
        "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'tiktok', ?, NULL, ?, ?, NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = excluded.status, viewer_count = NULL, observed_at = excluded.observed_at, detail_code = excluded.detail_code, viewer_count_observed_at = NULL WHERE integration_health.status <> excluded.status OR integration_health.detail_code IS NOT excluded.detail_code OR integration_health.observed_at <= ?",
      ).bind(crypto.randomUUID(), value.accountId, healthStatus, now, detail, new Date(Date.now() - 60_000).toISOString()).run();
      if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not update TikTok health status.", requestId);
      return Response.json({ status: healthStatus }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/providers/tiktok/ingest" && request.method === "POST") {
      if (!env.DB || !env.TIKTOK_CONNECTOR_INGEST_SECRET || !env.CHAT_ROOM) {
        return jsonError(503, "tiktok_connector_not_configured", "The isolated TikTok connector bridge is not configured.", requestId);
      }
      const timestamp = request.headers.get("x-riftpulse-timestamp") ?? "";
      const signature = request.headers.get("x-riftpulse-signature") ?? "";
      const rawBody = await request.text();
      if (new TextEncoder().encode(rawBody).byteLength > 16_384) return jsonError(413, "body_too_large", "Connector payload exceeds the size limit.", requestId);
      if (!await verifyTikTokConnectorSignature(timestamp, signature, rawBody, env.TIKTOK_CONNECTOR_INGEST_SECRET)) {
        return jsonError(401, "invalid_connector_signature", "Connector signature or timestamp is invalid.", requestId);
      }
      let parsed: unknown;
      try { parsed = JSON.parse(rawBody) as unknown; } catch { return jsonError(400, "invalid_connector_json", "Connector payload is not valid JSON.", requestId); }
      if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) return jsonError(400, "invalid_connector_payload", "Connector payload must be an object.", requestId);
      const body = parsed as Record<string, unknown>;
      if (typeof body.accountId !== "string" || !body.accountId || body.accountId.length > 128
        || typeof body.channelId !== "string" || !body.channelId || body.channelId.length > 128
        || typeof body.channelName !== "string" || body.channelName.length > 80
        || (body.kind !== "chat" && body.kind !== "event" && body.kind !== "viewers") || !body.payload || typeof body.payload !== "object" || Array.isArray(body.payload)) {
        return jsonError(400, "invalid_connector_payload", "Account, channel, kind, and event payload are required.", requestId);
      }
      const account = await env.DB.prepare("SELECT id FROM accounts WHERE id = ? LIMIT 1").bind(body.accountId).first<{ id: string }>();
      if (!account) return jsonError(404, "connector_account_not_found", "The target RiftPulse account does not exist.", requestId);
      const configured = await env.DB.prepare(
        "SELECT settings_json AS settingsJson FROM provider_settings WHERE account_id = ? AND provider = 'tiktok' LIMIT 1",
      ).bind(body.accountId).first<{ settingsJson: string }>();
      let configuredUsername = "";
      try {
        const settings = configured ? JSON.parse(configured.settingsJson) as Record<string, unknown> : {};
        configuredUsername = typeof settings.username === "string" ? settings.username.trim().replace(/^@/, "") : "";
      } catch { configuredUsername = ""; }
      if (!configuredUsername || configuredUsername.toLowerCase() !== String(body.channelName).replace(/^@/, "").toLowerCase()) {
        return jsonError(403, "tiktok_account_binding_mismatch", "The event does not match the TikTok username configured for this RiftPulse account.", requestId);
      }
      const now = new Date();
      let inserted = false;
      let eventKind: string | null = null;
      let normalizedViewerCount: number | null = null;
      if (body.kind === "chat") {
        const message = normalizeTikTokChatMessage(body.payload, body.channelId, body.channelName, now);
        if (!message) return jsonError(400, "invalid_tiktok_chat", "TikTok chat payload is missing required fields.", requestId);
        const stored = await persistNormalizedChatMessage(env.DB, body.accountId, message);
        if (!stored.ok) return jsonError(503, "chat_store_unavailable", "Could not store TikTok chat.", requestId);
        inserted = stored.inserted;
        if (inserted) {
          await publishChatMessage(env, body.accountId, message);
          await processSongRequestChatMessage(env, body.accountId, message);
        }
      } else if (body.kind === "viewers") {
        const event = normalizeTikTokProviderEvent("roomUser", body.payload, body.channelId, body.channelName, now);
        if (!event || event.kind !== "viewer_count") return jsonError(400, "invalid_tiktok_viewers", "TikTok viewer statistics are invalid.", requestId);
        eventKind = event.kind;
        normalizedViewerCount = event.quantity;
      } else {
        if (typeof body.eventName !== "string" || body.eventName.length > 80) return jsonError(400, "invalid_tiktok_event", "TikTok event name is required.", requestId);
        const event = normalizeTikTokProviderEvent(body.eventName, body.payload, body.channelId, body.channelName, now);
        if (!event) return jsonError(400, "invalid_tiktok_event", "TikTok event type or payload is not supported.", requestId);
        eventKind = event.kind;
        if (event.kind === "viewer_count") {
          // ROOM_USER is periodic telemetry, not a user-facing event. Update the live
          // count below without persisting/broadcasting a new feed row every interval.
          normalizedViewerCount = event.quantity;
        } else {
          const stored = await persistNormalizedProviderEvent(env.DB, body.accountId, event);
          if (!stored.ok) return jsonError(503, "provider_event_store_unavailable", "Could not store TikTok stream event.", requestId);
          inserted = stored.inserted;
          if (inserted) await publishProviderEvent(env, body.accountId, event);
        }
      }
      const connection = await env.DB.prepare(
        "INSERT INTO provider_connections (id, account_id, provider, external_account_id, display_name, status, connected_at, updated_at) VALUES (?, ?, 'tiktok', ?, ?, 'connected', ?, ?) ON CONFLICT(account_id, provider) DO UPDATE SET external_account_id = excluded.external_account_id, display_name = excluded.display_name, status = 'connected', connected_at = COALESCE(provider_connections.connected_at, excluded.connected_at), updated_at = excluded.updated_at WHERE provider_connections.status <> 'connected' OR provider_connections.external_account_id IS NOT excluded.external_account_id OR provider_connections.display_name IS NOT excluded.display_name"
      ).bind(crypto.randomUUID(), body.accountId, body.channelId, body.channelName, now.toISOString(), now.toISOString()).run();
      if (!connection.success) return jsonError(503, "provider_connection_store_unavailable", "Could not update TikTok connector status.", requestId);
      const viewerCount = (body.kind === "viewers" || (body.kind === "event" && eventKind === "viewer_count"))
        && normalizedViewerCount !== null && Number.isSafeInteger(normalizedViewerCount) && normalizedViewerCount >= 0
        ? normalizedViewerCount : null;
      const health = await env.DB.prepare(
        "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'tiktok', 'healthy', ?, ?, NULL, ?) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'healthy', viewer_count = COALESCE(excluded.viewer_count, integration_health.viewer_count), observed_at = excluded.observed_at, detail_code = NULL, viewer_count_observed_at = COALESCE(excluded.viewer_count_observed_at, integration_health.viewer_count_observed_at) WHERE integration_health.status <> 'healthy' OR integration_health.detail_code IS NOT NULL OR (excluded.viewer_count IS NOT NULL AND integration_health.viewer_count IS NOT excluded.viewer_count) OR integration_health.observed_at <= ?"
      ).bind(crypto.randomUUID(), body.accountId, viewerCount, now.toISOString(), viewerCount === null ? null : now.toISOString(), new Date(now.getTime() - 60_000).toISOString()).run();
      if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not update TikTok connector health.", requestId);
      return Response.json({ status: eventKind === "viewer_count" ? "accepted" : inserted ? "accepted" : "duplicate", kind: body.kind, eventKind }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/providers/connections" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Provider storage is not configured.", requestId);
      const result = await env.DB.prepare(
        "SELECT pc.provider, pc.display_name AS displayName, pc.status, pc.connected_at AS connectedAt, ih.status AS healthStatus, ih.detail_code AS healthDetailCode FROM provider_connections pc LEFT JOIN integration_health ih ON ih.account_id = pc.account_id AND ih.provider = pc.provider WHERE pc.account_id = ?",
      ).bind(authContext.userId).all<{ provider: string; displayName: string | null; status: string; connectedAt: string | null; healthStatus: string | null; healthDetailCode: string | null }>();
      if (!result.success) return jsonError(503, "provider_store_unavailable", "Could not load provider connections.", requestId);
      const rows = new Map((result.results ?? []).map(row => [row.provider, row]));
      const tiktokSettings = await env.DB.prepare(
        "SELECT settings_json AS settingsJson FROM provider_settings WHERE account_id = ? AND provider = 'tiktok' LIMIT 1",
      ).bind(authContext.userId).first<{ settingsJson: string }>();
      let tiktokUsername = "";
      try {
        const settings = tiktokSettings ? JSON.parse(tiktokSettings.settingsJson) as Record<string, unknown> : {};
        tiktokUsername = typeof settings.username === "string" ? settings.username.trim().replace(/^@/, "") : "";
      } catch { tiktokUsername = ""; }
      const hasTikTokUsername = /^[A-Za-z0-9._]{2,24}$/.test(tiktokUsername);
      const twitchConfigured = !!(env.TWITCH_CLIENT_ID && env.TWITCH_CLIENT_SECRET && env.TOKEN_ENCRYPTION_KEY && env.APP_BASE_URL);
      const youtubeConfigured = !!(env.YOUTUBE_CLIENT_ID && env.YOUTUBE_CLIENT_SECRET && env.TOKEN_ENCRYPTION_KEY && env.APP_BASE_URL);
      const tiktokConfigured = hasTikTokUsername && !!(env.TIKTOK_CONNECTOR_INGEST_SECRET && env.APP_BASE_URL);
      const connections = PROVIDERS.map(provider => {
        const row = rows.get(provider);
        const isConfiguredTikTok = provider === "tiktok" && hasTikTokUsername;
        return {
          provider,
          // TikTok is Connected in Integrations once its username is saved.
          // Provider Health separately reflects whether a LIVE session is detected.
          status: isConfiguredTikTok ? "connected" : row?.status ?? "disconnected",
          displayName: isConfiguredTikTok ? tiktokUsername : row?.displayName ?? null,
          connectedAt: row?.connectedAt ?? null,
          configured: provider === "twitch" ? twitchConfigured : provider === "youtube" ? youtubeConfigured : provider === "tiktok" ? tiktokConfigured : false,
          detailCode: provider === "tiktok" && !hasTikTokUsername ? "tiktok_username_required"
            : provider === "tiktok" && !tiktokConfigured ? "tiktok_connector_not_configured"
            : provider === "twitch" && !twitchConfigured ? "oauth_credentials_not_configured"
            : provider === "youtube" && !youtubeConfigured ? "oauth_credentials_not_configured"
            : provider === "twitch" && row?.status === "connected" && row.healthStatus !== "healthy" ? row?.healthDetailCode ?? "eventsub_subscription_pending"
            : provider === "youtube" && row?.status === "connected" && row.healthStatus !== "healthy" ? row?.healthDetailCode ?? "live_chat_polling_pending"
            : row?.healthDetailCode ?? null,
        };
      });
      return Response.json({ connections }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/providers/youtube/connect" && request.method === "POST") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Provider storage is not configured.", requestId);
      if (!env.YOUTUBE_CLIENT_ID || !env.YOUTUBE_CLIENT_SECRET || !env.TOKEN_ENCRYPTION_KEY || !env.APP_BASE_URL) {
        return jsonError(503, "youtube_oauth_not_configured", "Google OAuth credentials, app URL, and token encryption key must be configured locally first.", requestId);
      }
      let appUrl: URL, redirectUri: URL, redirectUriValue: string;
      try {
        appUrl = new URL(env.APP_BASE_URL);
        redirectUriValue = env.YOUTUBE_REDIRECT_URI?.trim() || appUrl.origin;
        redirectUri = new URL(redirectUriValue);
      } catch {
        return jsonError(503, "youtube_oauth_not_configured", "The YouTube OAuth callback URL is invalid.", requestId);
      }
      if (redirectUri.origin !== appUrl.origin || redirectUri.pathname !== "/"
        || redirectUri.username || redirectUri.password || redirectUri.search || redirectUri.hash
        || redirectUriValue !== appUrl.origin
        || (redirectUri.protocol !== "https:" && !["localhost", "127.0.0.1"].includes(redirectUri.hostname))) {
        return jsonError(503, "youtube_oauth_not_configured", "The callback must be the exact same-origin registered Google OAuth homepage URL.", requestId);
      }

      const now = new Date();
      const nowIso = now.toISOString();
      const expiresAt = new Date(now.getTime() + 10 * 60_000).toISOString();
      const cleanup = await env.DB.prepare(
        "DELETE FROM provider_oauth_states WHERE expires_at <= ? OR (account_id = ? AND provider = 'youtube' AND consumed_at IS NULL)",
      ).bind(nowIso, authContext.userId).run();
      if (!cleanup.success) return jsonError(503, "oauth_state_store_unavailable", "Could not prepare a secure authorization attempt.", requestId);
      const state = createOAuthState();
      const digest = await digestOAuthState(state);
      const inserted = await env.DB.prepare(
        "INSERT INTO provider_oauth_states (state_digest, account_id, provider, created_at, expires_at, consumed_at) VALUES (?, ?, 'youtube', ?, ?, NULL)",
      ).bind(digest, authContext.userId, nowIso, expiresAt).run();
      if (!inserted.success) return jsonError(503, "oauth_state_store_unavailable", "Could not start a secure authorization attempt.", requestId);

      const authorizationUrl = new URL("https://accounts.google.com/o/oauth2/v2/auth");
      authorizationUrl.searchParams.set("client_id", env.YOUTUBE_CLIENT_ID);
      authorizationUrl.searchParams.set("redirect_uri", redirectUriValue);
      authorizationUrl.searchParams.set("response_type", "code");
      authorizationUrl.searchParams.set("scope", "https://www.googleapis.com/auth/youtube.readonly");
      authorizationUrl.searchParams.set("access_type", "offline");
      authorizationUrl.searchParams.set("include_granted_scopes", "true");
      authorizationUrl.searchParams.set("prompt", "consent");
      authorizationUrl.searchParams.set("state", state);
      return Response.json({ authorizationUrl: authorizationUrl.toString() }, {
        headers: { ...JSON_HEADERS, "set-cookie": youtubeStateCookie(state, redirectUri.protocol === "https:") },
      });
    }

    if (url.pathname === "/api/v1/providers/twitch/connect" && request.method === "POST") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Provider storage is not configured.", requestId);
      if (!env.TWITCH_CLIENT_ID || !env.TWITCH_CLIENT_SECRET || !env.TOKEN_ENCRYPTION_KEY || !env.APP_BASE_URL) {
        return jsonError(503, "twitch_oauth_not_configured", "Twitch OAuth credentials, app URL, and token encryption key must be configured.", requestId);
      }

      const redirectUri = resolveTwitchRedirectUri(env);
      if (!redirectUri) {
        return jsonError(503, "twitch_oauth_not_configured", "The Twitch callback must match the registered same-origin URL.", requestId);
      }

      try {
        const authorizationUrl = await beginTwitchOAuth({
          db: env.DB,
          accountId: authContext.userId,
          clientId: env.TWITCH_CLIENT_ID,
          redirectUri: redirectUri.toString(),
        });
        console.info("twitch_oauth_started", JSON.stringify({ callbackHost: new URL(redirectUri).host, callbackPath: "/" }));
        // Return the authorization URL as same-origin JSON. The frontend checks
        // Twitch origin and path before navigating; no cross-origin proxy redirect is needed.
        return Response.json({ authorizationUrl }, { headers: JSON_HEADERS });
      } catch {
        console.error("twitch_oauth_start_failed");
        return jsonError(503, "oauth_state_store_unavailable", "RiftPulse could not start a secure Twitch authorization. Try again.", requestId);
      }
    }

    if (url.pathname === "/api/v1/providers/twitch/callback" && request.method === "GET") {
      const state = url.searchParams.get("state");
      const redirectUri = resolveTwitchRedirectUri(env);
      const result: Awaited<ReturnType<typeof completeTwitchOAuth>> =
        !env.DB || !env.TWITCH_CLIENT_ID || !env.TWITCH_CLIENT_SECRET
          || !env.TOKEN_ENCRYPTION_KEY || !redirectUri
          ? { ok: false, reason: "storage_failed", stage: "configuration" }
          : await completeTwitchOAuth({
            db: env.DB,
            state,
            code: url.searchParams.get("code"),
            providerError: url.searchParams.get("error"),
            clientId: env.TWITCH_CLIENT_ID,
            clientSecret: env.TWITCH_CLIENT_SECRET,
            encryptionKey: env.TOKEN_ENCRYPTION_KEY,
            redirectUri: redirectUri.toString(),
          });

      if (result.ok) {
        console.info("twitch_oauth_completed", JSON.stringify({ stage: "persisted" }));
        return providerRedirect(env, "twitch", "connected");
      }

      console.warn("twitch_oauth_failed", JSON.stringify({ reason: result.reason, stage: result.stage }));
      return providerRedirect(env, "twitch", result.reason === "authorization_denied" ? "denied" : "failed", result.reason);
    }
    if (url.pathname === "/api/v1/providers/youtube/callback" && request.method === "GET") {
      const state = url.searchParams.get("state");
      const cookieState = readCookie(request, "rp_youtube_oauth_state");
      const secureCookie = url.protocol === "https:";
      const finish = (status: string) => {
        const response = providerRedirect(env, "youtube", status);
        response.headers.append("set-cookie", youtubeStateCookie(null, secureCookie));
        response.headers.set("cache-control", "no-store");
        response.headers.set("referrer-policy", "no-referrer");
        return response;
      };
      if (!env.DB || !env.YOUTUBE_CLIENT_ID || !env.YOUTUBE_CLIENT_SECRET || !env.TOKEN_ENCRYPTION_KEY || !env.APP_BASE_URL
        || !state || state !== cookieState || !/^[a-f0-9]{64}$/i.test(state)) return finish("failed");
      const digest = await digestOAuthState(state);
      const now = new Date();
      const claimedState = await env.DB.prepare(
        "UPDATE provider_oauth_states SET consumed_at = ? WHERE state_digest = ? AND provider = 'youtube' AND consumed_at IS NULL AND expires_at > ? RETURNING account_id",
      ).bind(now.toISOString(), digest, now.toISOString()).first<{ account_id: string }>();
      if (!claimedState?.account_id) return finish("failed");
      if (url.searchParams.has("error")) return finish("denied");
      const code = url.searchParams.get("code");
      if (!code || code.length > 2048) return finish("failed");

      let appUrl: URL, redirectUri: URL, redirectUriValue: string;
      try {
        appUrl = new URL(env.APP_BASE_URL);
        redirectUriValue = env.YOUTUBE_REDIRECT_URI?.trim() || appUrl.origin;
        redirectUri = new URL(redirectUriValue);
      } catch { return finish("failed"); }
      if (redirectUri.origin !== appUrl.origin || redirectUri.pathname !== "/"
        || redirectUri.username || redirectUri.password || redirectUri.search || redirectUri.hash
        || redirectUriValue !== appUrl.origin) return finish("failed");

      try {
        const tokenResponse = await fetch("https://oauth2.googleapis.com/token", {
          method: "POST",
          headers: { "content-type": "application/x-www-form-urlencoded", accept: "application/json" },
          body: new URLSearchParams({
            client_id: env.YOUTUBE_CLIENT_ID,
            client_secret: env.YOUTUBE_CLIENT_SECRET,
            code,
            grant_type: "authorization_code",
            redirect_uri: redirectUriValue,
          }),
        });
        if (!tokenResponse.ok) return finish("failed");
        const tokenPayload: unknown = await tokenResponse.json();
        if (!tokenPayload || typeof tokenPayload !== "object" || Array.isArray(tokenPayload)) return finish("failed");
        const token = tokenPayload as Record<string, unknown>;
        if (typeof token.access_token !== "string" || !token.access_token
          || typeof token.refresh_token !== "string" || !token.refresh_token
          || typeof token.expires_in !== "number" || !Number.isFinite(token.expires_in) || token.expires_in <= 0
          || typeof token.scope !== "string") return finish("failed");
        const scopes = token.scope.split(/\s+/).filter(Boolean);
        if (!scopes.includes("https://www.googleapis.com/auth/youtube.readonly")) return finish("failed");

        const channelResponse = await fetch("https://www.googleapis.com/youtube/v3/channels?part=id%2Csnippet&mine=true", {
          headers: { authorization: "Bearer " + token.access_token, accept: "application/json" },
        });
        if (!channelResponse.ok) return finish("failed");
        const channelPayload: unknown = await channelResponse.json();
        if (!channelPayload || typeof channelPayload !== "object" || Array.isArray(channelPayload)) return finish("failed");
        const items = (channelPayload as Record<string, unknown>).items;
        if (!Array.isArray(items) || !items.length || !items[0] || typeof items[0] !== "object" || Array.isArray(items[0])) return finish("failed");
        const channel = items[0] as Record<string, unknown>;
        const snippet = typeof channel.snippet === "object" && channel.snippet !== null && !Array.isArray(channel.snippet)
          ? channel.snippet as Record<string, unknown> : {};
        if (typeof channel.id !== "string" || !channel.id) return finish("failed");

        const saved = await persistProviderTokens(env.DB, {
          accountId: claimedState.account_id, provider: "youtube", externalAccountId: channel.id,
          displayName: typeof snippet.title === "string" ? snippet.title : null,
          accessToken: token.access_token, refreshToken: token.refresh_token,
          tokenExpiresAt: new Date(Date.now() + token.expires_in * 1000).toISOString(), scopes,
        }, env.TOKEN_ENCRYPTION_KEY);
        if (!saved.ok) return finish("failed");

        const health = await env.DB.prepare(
          "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'youtube', 'degraded', NULL, ?, 'live_chat_polling_pending', NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'degraded', viewer_count = NULL, observed_at = excluded.observed_at, detail_code = 'live_chat_polling_pending', viewer_count_observed_at = NULL",
        ).bind(crypto.randomUUID(), claimedState.account_id, new Date().toISOString()).run();
        if (!health.success) return finish("failed");
        return finish("connected");
      } catch {
        return finish("failed");
      }
    }

    if (url.pathname === "/api/v1/providers/twitch/live-check" && request.method === "POST") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB || !env.TWITCH_CLIENT_ID || !env.TWITCH_CLIENT_SECRET) {
        return jsonError(503, "twitch_live_check_not_configured", "Twitch app credentials and provider storage must be configured.", requestId);
      }
      const connection = await env.DB.prepare(
        "SELECT external_account_id AS externalAccountId FROM provider_connections WHERE account_id = ? AND provider = 'twitch' AND status = 'connected' LIMIT 1",
      ).bind(authContext.userId).first<{ externalAccountId: string | null }>();
      if (!connection?.externalAccountId) return jsonError(409, "twitch_not_connected", "Connect Twitch before checking its LIVE status.", requestId);
      try {
        const tokenResponse = await fetch("https://id.twitch.tv/oauth2/token", {
          method: "POST",
          headers: { "content-type": "application/x-www-form-urlencoded", accept: "application/json" },
          body: new URLSearchParams({
            client_id: env.TWITCH_CLIENT_ID,
            client_secret: env.TWITCH_CLIENT_SECRET,
            grant_type: "client_credentials",
          }),
        });
        if (!tokenResponse.ok) return jsonError(502, "twitch_app_token_failed", "Could not obtain the Twitch application token.", requestId);
        const tokenPayload: unknown = await tokenResponse.json();
        const appToken = tokenPayload && typeof tokenPayload === "object" && !Array.isArray(tokenPayload)
          ? (tokenPayload as Record<string, unknown>).access_token : null;
        if (typeof appToken !== "string" || !appToken) return jsonError(502, "twitch_app_token_failed", "Twitch returned an invalid application token.", requestId);
        const streamsUrl = new URL("https://api.twitch.tv/helix/streams");
        streamsUrl.searchParams.set("user_id", connection.externalAccountId);
        const streamsResponse = await fetch(streamsUrl, {
          headers: { "Client-Id": env.TWITCH_CLIENT_ID, authorization: "Bearer " + appToken, accept: "application/json" },
        });
        if (!streamsResponse.ok) {
          await env.DB.prepare(
            "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', 'degraded', NULL, ?, 'live_check_failed', NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'degraded', viewer_count = NULL, observed_at = excluded.observed_at, detail_code = 'live_check_failed', viewer_count_observed_at = NULL",
          ).bind(crypto.randomUUID(), authContext.userId, new Date().toISOString()).run();
          return jsonError(502, "twitch_live_check_failed", "Twitch could not confirm the channel LIVE status.", requestId);
        }
        const payload: unknown = await streamsResponse.json();
        const streamRows = payload && typeof payload === "object" && !Array.isArray(payload)
          ? (payload as Record<string, unknown>).data : null;
        const stream = Array.isArray(streamRows) && streamRows.length > 0 && streamRows[0] && typeof streamRows[0] === "object"
          ? streamRows[0] as Record<string, unknown> : null;
        const now = new Date().toISOString();
        const viewerCount = typeof stream?.viewer_count === "number" && Number.isFinite(stream.viewer_count) ? stream.viewer_count : null;
        const live = !!stream;
        const health = await env.DB.prepare(
          "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', ?, ?, ?, ?, ?) ON CONFLICT(account_id, provider) DO UPDATE SET status = excluded.status, viewer_count = excluded.viewer_count, observed_at = excluded.observed_at, detail_code = excluded.detail_code, viewer_count_observed_at = excluded.viewer_count_observed_at",
        ).bind(crypto.randomUUID(), authContext.userId, live ? "healthy" : "degraded", live ? viewerCount : null, now, live ? "live_detected" : "not_live", live && viewerCount !== null ? now : null).run();
        if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not store Twitch LIVE status.", requestId);
        return Response.json({ status: live ? "live" : "not_live", viewerCount: live ? viewerCount : null, checkedAt: now }, { headers: JSON_HEADERS });
      } catch {
        return jsonError(502, "twitch_live_check_failed", "Could not check Twitch LIVE status.", requestId);
      }
    }
    if (url.pathname === "/api/v1/providers/twitch/eventsub/subscribe" && request.method === "POST") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Provider storage is not configured.", requestId);
      if (!env.TWITCH_CLIENT_ID || !env.TWITCH_CLIENT_SECRET || !env.TWITCH_EVENTSUB_SECRET
        || env.TWITCH_EVENTSUB_SECRET.length < 10 || env.TWITCH_EVENTSUB_SECRET.length > 100 || !env.TOKEN_ENCRYPTION_KEY || !env.APP_BASE_URL) {
        return jsonError(503, "twitch_eventsub_not_configured", "Twitch app credentials, EventSub secret, token key, and app URL must be configured.", requestId);
      }

      let appUrl: URL;
      let callbackUrl: URL;
      try {
        appUrl = new URL(env.APP_BASE_URL);
        callbackUrl = new URL("/api/v1/providers/twitch/webhook", appUrl);
      } catch {
        return jsonError(503, "twitch_eventsub_not_configured", "The Twitch webhook URL is invalid.", requestId);
      }
      if (callbackUrl.protocol !== "https:" || callbackUrl.origin !== appUrl.origin || callbackUrl.username || callbackUrl.password) {
        return jsonError(503, "twitch_eventsub_requires_https", "Twitch webhook subscriptions require a public HTTPS callback on port 443.", requestId);
      }

      const connection = await env.DB.prepare(
        "SELECT external_account_id AS externalAccountId FROM provider_connections WHERE account_id = ? AND provider = 'twitch' AND status = 'connected' LIMIT 1",
      ).bind(authContext.userId).first<{ externalAccountId: string | null }>();
      if (!connection?.externalAccountId) return jsonError(409, "twitch_not_connected", "Connect a Twitch account before enabling chat events.", requestId);

      const stored = await ensureFreshTwitchProviderTokens(
        env.DB, authContext.userId, env.TWITCH_CLIENT_ID, env.TWITCH_CLIENT_SECRET, env.TOKEN_ENCRYPTION_KEY,
      );
      if (!stored.ok) return jsonError(409, "twitch_token_unavailable", "Reconnect Twitch and grant the required chat permissions.", requestId);
      if (stored.externalAccountId !== connection.externalAccountId) {
        return jsonError(409, "twitch_account_mismatch", "Reconnect the intended Twitch account before enabling chat events.", requestId);
      }
      try {
        // This endpoint uses webhook transport. Twitch requires an APP access
        // token for webhook subscriptions; using the broadcaster user token
        // causes Twitch to reject the create/list calls. The saved broadcaster
        // user token scopes above are the consent grants that authorize these
        // subscriptions for this client ID.
        const appTokenResponse = await fetch("https://id.twitch.tv/oauth2/token", {
          method: "POST",
          headers: { "content-type": "application/x-www-form-urlencoded", accept: "application/json" },
          body: new URLSearchParams({
            client_id: env.TWITCH_CLIENT_ID,
            client_secret: env.TWITCH_CLIENT_SECRET,
            grant_type: "client_credentials",
          }),
        });
        if (!appTokenResponse.ok) return jsonError(502, "twitch_app_token_failed", "Could not obtain the Twitch application token.", requestId);
        const appTokenPayload: unknown = await appTokenResponse.json();
        if (!appTokenPayload || typeof appTokenPayload !== "object" || Array.isArray(appTokenPayload)) {
          return jsonError(502, "twitch_app_token_failed", "Twitch returned an invalid application token response.", requestId);
        }
        const appToken = (appTokenPayload as Record<string, unknown>).access_token;
        if (typeof appToken !== "string" || !appToken) return jsonError(502, "twitch_app_token_failed", "Twitch returned an invalid application token response.", requestId);

        const subscriptionSpecs = [
          { type: "channel.chat.message", version: "1", condition: { broadcaster_user_id: connection.externalAccountId, user_id: connection.externalAccountId } },
          { type: "channel.follow", version: "2", condition: { broadcaster_user_id: connection.externalAccountId, moderator_user_id: connection.externalAccountId } },
          { type: "channel.subscribe", version: "1", condition: { broadcaster_user_id: connection.externalAccountId } },
          { type: "channel.subscription.gift", version: "1", condition: { broadcaster_user_id: connection.externalAccountId } },
          { type: "channel.subscription.message", version: "1", condition: { broadcaster_user_id: connection.externalAccountId } },
          { type: "channel.cheer", version: "1", condition: { broadcaster_user_id: connection.externalAccountId } },
        ];
        let allEnabled = true;
        for (const spec of subscriptionSpecs) {
          const listUrl = new URL("https://api.twitch.tv/helix/eventsub/subscriptions");
          listUrl.searchParams.set("type", spec.type);
          listUrl.searchParams.set("first", "100");
          const existingResponse = await fetch(listUrl, {
            headers: { "Client-Id": env.TWITCH_CLIENT_ID, authorization: "Bearer " + appToken, accept: "application/json" },
          });
          if (!existingResponse.ok) return jsonError(502, "twitch_eventsub_lookup_failed", "Could not check existing Twitch EventSub subscriptions.", requestId);
          const existingPayload: unknown = await existingResponse.json();
          const existingData = typeof existingPayload === "object" && existingPayload !== null && !Array.isArray(existingPayload)
            ? (existingPayload as Record<string, unknown>).data : null;
          const existing = Array.isArray(existingData) ? existingData.find(item => {
            if (!item || typeof item !== "object" || Array.isArray(item)) return false;
            const sub = item as Record<string, unknown>;
            const condition = typeof sub.condition === "object" && sub.condition !== null ? sub.condition as Record<string, unknown> : {};
            const transport = typeof sub.transport === "object" && sub.transport !== null ? sub.transport as Record<string, unknown> : {};
            return sub.type === spec.type && ["enabled", "webhook_callback_verification_pending"].includes(String(sub.status))
              && Object.entries(spec.condition).every(([key, value]) => condition[key] === value)
              && transport.method === "webhook" && transport.callback === callbackUrl.toString();
          }) : null;

          if (existing && typeof existing === "object" && !Array.isArray(existing)) {
            if ((existing as Record<string, unknown>).status !== "enabled") allEnabled = false;
            continue;
          }
          const createResponse = await fetch("https://api.twitch.tv/helix/eventsub/subscriptions", {
            method: "POST",
            headers: {
              "Client-Id": env.TWITCH_CLIENT_ID,
              authorization: "Bearer " + appToken,
              "content-type": "application/json",
              accept: "application/json",
            },
            body: JSON.stringify({
              type: spec.type, version: spec.version, condition: spec.condition,
              transport: { method: "webhook", callback: callbackUrl.toString(), secret: env.TWITCH_EVENTSUB_SECRET },
            }),
          });
          if (!createResponse.ok) {
            const twitchErrorBody = (await createResponse.text()).slice(0, 400);
            await env.DB.prepare(
              "UPDATE integration_health SET status = 'degraded', observed_at = ?, detail_code = 'eventsub_subscription_failed' WHERE account_id = ? AND provider = 'twitch'",
            ).bind(new Date().toISOString(), authContext.userId).run();
            console.warn("twitch_eventsub_create_failed", JSON.stringify({ type: spec.type, status: createResponse.status, detail: twitchErrorBody }));
            return jsonError(502, "twitch_eventsub_subscription_failed", "Twitch rejected the " + spec.type + " subscription (HTTP " + createResponse.status + "). " + twitchErrorBody, requestId);
          }
          allEnabled = false;
        }

        const now = new Date().toISOString();
        if (allEnabled) {
          const health = await env.DB.prepare(
            "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', 'healthy', NULL, ?, NULL, NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'healthy', viewer_count = NULL, observed_at = excluded.observed_at, detail_code = NULL, viewer_count_observed_at = NULL",
          ).bind(crypto.randomUUID(), authContext.userId, now).run();
          if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not update Twitch provider setup status.", requestId);
          return Response.json({ status: "subscribed", alreadyEnabled: true, subscriptions: subscriptionSpecs.map(spec => spec.type) }, { headers: JSON_HEADERS });
        }
        const health = await env.DB.prepare(
          "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', 'degraded', NULL, ?, 'eventsub_verification_pending', NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'degraded', viewer_count = NULL, observed_at = excluded.observed_at, detail_code = 'eventsub_verification_pending', viewer_count_observed_at = NULL",
        ).bind(crypto.randomUUID(), authContext.userId, now).run();
        if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not update Twitch provider setup status.", requestId);
        return Response.json({ status: "verification_pending", alreadyEnabled: false, subscriptions: subscriptionSpecs.map(spec => spec.type) }, { headers: JSON_HEADERS });
      } catch {
        return jsonError(502, "twitch_eventsub_setup_failed", "Could not complete Twitch chat setup.", requestId);
      }
    }

    const disconnectProviderMatch = url.pathname.match(/^\/api\/v1\/providers\/(twitch|youtube|tiktok)$/);
    if (disconnectProviderMatch && request.method === "DELETE") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Provider storage is not configured.", requestId);
      const provider = disconnectProviderMatch[1] as typeof PROVIDERS[number];
      if (provider === "tiktok") return jsonError(409, "connector_lifecycle_managed_separately", "TikTok bridge lifecycle is managed separately from OAuth connections.", requestId);
      if (!await disconnectProvider(env.DB, authContext.userId, provider)) return jsonError(503, "provider_store_unavailable", "Could not disconnect provider.", requestId);      if (provider === "youtube") {
        const cleanup = await env.DB.batch([
          env.DB.prepare("DELETE FROM youtube_live_chat_cursors WHERE account_id = ?").bind(authContext.userId),
          env.DB.prepare("DELETE FROM provider_oauth_states WHERE account_id = ? AND provider = 'youtube'").bind(authContext.userId),
        ]);
        if (cleanup.some(result => !result.success)) return jsonError(503, "youtube_disconnect_cleanup_failed", "YouTube was disconnected, but pending authorization or chat cursor cleanup failed.", requestId);
      }
      const health = await env.DB.prepare(
        "UPDATE integration_health SET status = 'disconnected', viewer_count = NULL, viewer_count_observed_at = NULL, observed_at = ?, detail_code = 'user_disconnected' WHERE account_id = ? AND provider = ?",
      ).bind(new Date().toISOString(), authContext.userId, provider).run();
      if (!health.success) return jsonError(503, "provider_health_update_failed", "Provider was disconnected but health status could not be updated.", requestId);
      return Response.json({ status: "disconnected", provider }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/providers/twitch/webhook" && request.method === "POST") {
      if (!env.DB) return jsonError(503, "database_unavailable", "Database binding is not configured.", requestId);
      if (!env.TWITCH_EVENTSUB_SECRET || env.TWITCH_EVENTSUB_SECRET.length < 10 || env.TWITCH_EVENTSUB_SECRET.length > 100) {
        return jsonError(503, "twitch_webhook_not_configured", "Twitch EventSub webhook verification is not configured.", requestId);
      }
      const declaredLength = Number(request.headers.get("content-length") ?? "0");
      if (Number.isFinite(declaredLength) && declaredLength > 65_536) {
        return jsonError(413, "body_too_large", "Webhook body exceeds 64 KiB.", requestId);
      }
      const rawBody = await request.text();
      if (new TextEncoder().encode(rawBody).byteLength > 65_536) {
        return jsonError(413, "body_too_large", "Webhook body exceeds 64 KiB.", requestId);
      }
      const messageId = request.headers.get("Twitch-Eventsub-Message-Id");
      const timestamp = request.headers.get("Twitch-Eventsub-Message-Timestamp");
      const signature = request.headers.get("Twitch-Eventsub-Message-Signature");
      const messageType = request.headers.get("Twitch-Eventsub-Message-Type");
      if (!messageId || !timestamp || !signature || !messageType) {
        return jsonError(400, "webhook_headers_missing", "Required Twitch EventSub headers are missing.", requestId);
      }
      const validSignature = await verifyTwitchEventSubSignature(
        { messageId, timestamp, signature, rawBody }, env.TWITCH_EVENTSUB_SECRET,
      );
      if (!validSignature) return jsonError(401, "invalid_webhook_signature", "Twitch EventSub signature or timestamp is invalid.", requestId);

      let payload: unknown;
      try { payload = JSON.parse(rawBody) as unknown; }
      catch { return jsonError(400, "invalid_webhook_json", "Webhook body is not valid JSON.", requestId); }
      const root = typeof payload === "object" && payload !== null && !Array.isArray(payload)
        ? payload as Record<string, unknown> : null;
      if (!root) return jsonError(400, "invalid_webhook_json", "Webhook body must be a JSON object.", requestId);

      if (messageType === "webhook_callback_verification") {
        const challenge = typeof root.challenge === "string" ? root.challenge : "";
        if (!challenge || challenge.length > 512) return jsonError(400, "invalid_challenge", "Twitch challenge is invalid.", requestId);
        const subscription = typeof root.subscription === "object" && root.subscription !== null && !Array.isArray(root.subscription)
          ? root.subscription as Record<string, unknown> : {};
        const condition = typeof subscription.condition === "object" && subscription.condition !== null && !Array.isArray(subscription.condition)
          ? subscription.condition as Record<string, unknown> : {};
        const broadcasterId = typeof condition.broadcaster_user_id === "string" ? condition.broadcaster_user_id : "";
        if (subscription.type === "channel.chat.message" && subscription.version === "1" && broadcasterId) {
          const connections = await env.DB.prepare(
            "SELECT account_id FROM provider_connections WHERE provider = 'twitch' AND external_account_id = ? AND status = 'connected'",
          ).bind(broadcasterId).all<{ account_id: string }>();
          if (!connections.success) return jsonError(503, "provider_connection_lookup_failed", "Could not confirm Twitch webhook setup.", requestId);
          const now = new Date().toISOString();
          for (const connection of connections.results ?? []) {
            const health = await env.DB.prepare(
              "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', 'healthy', NULL, ?, NULL, NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'healthy', viewer_count = NULL, observed_at = excluded.observed_at, detail_code = NULL, viewer_count_observed_at = NULL",
            ).bind(crypto.randomUUID(), connection.account_id, now).run();
            if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not confirm Twitch webhook setup.", requestId);
          }
        }
        return new Response(challenge, { headers: { "content-type": "text/plain; charset=utf-8", "cache-control": "no-store" } });
      }

      if (messageType === "revocation") {
        const subscription = typeof root.subscription === "object" && root.subscription !== null
          ? root.subscription as Record<string, unknown> : {};
        const condition = typeof subscription.condition === "object" && subscription.condition !== null
          ? subscription.condition as Record<string, unknown> : {};
        const broadcasterId = typeof condition.broadcaster_user_id === "string" ? condition.broadcaster_user_id : "";
        if (!broadcasterId) return Response.json({ status: "ignored", reason: "missing_broadcaster" }, { status: 202, headers: JSON_HEADERS });
        const now = new Date().toISOString();
        const connections = await env.DB.prepare(
          "SELECT account_id FROM provider_connections WHERE provider = 'twitch' AND external_account_id = ?",
        ).bind(broadcasterId).all<{ account_id: string }>();
        if (!connections.success) return jsonError(503, "provider_connection_lookup_failed", "Could not route Twitch revocation.", requestId);
        for (const connection of connections.results ?? []) {
          const updatedConnection = await env.DB.prepare(
            "UPDATE provider_connections SET status = 'degraded', updated_at = ? WHERE account_id = ? AND provider = 'twitch'",
          ).bind(now, connection.account_id).run();
          if (!updatedConnection.success) return jsonError(503, "provider_connection_update_failed", "Could not update Twitch connection health.", requestId);
          const updatedHealth = await env.DB.prepare(
            "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', 'degraded', NULL, ?, 'eventsub_revoked', NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'degraded', observed_at = excluded.observed_at, detail_code = 'eventsub_revoked'",
          ).bind(crypto.randomUUID(), connection.account_id, now).run();
          if (!updatedHealth.success) return jsonError(503, "provider_health_update_failed", "Could not update Twitch provider health.", requestId);
        }
        return Response.json({ status: "revocation_recorded" }, { headers: JSON_HEADERS });
      }

      if (messageType !== "notification") {
        return Response.json({ status: "ignored", reason: "unsupported_message_type" }, { status: 202, headers: JSON_HEADERS });
      }
      const subscription = typeof root.subscription === "object" && root.subscription !== null
        ? root.subscription as Record<string, unknown> : {};
      if (subscription.type !== "channel.chat.message" || subscription.version !== "1") {
        const event = normalizePlatformProviderEvent("twitch", String(subscription.type ?? ""), payload, messageId);
        if (!event) return Response.json({ status: "ignored", reason: "unsupported_event" }, { status: 202, headers: JSON_HEADERS });
        const connections = await env.DB.prepare(
          "SELECT account_id FROM provider_connections WHERE provider = 'twitch' AND external_account_id = ? AND status = 'connected'",
        ).bind(event.channelId).all<{ account_id: string }>();
        if (!connections.success) return jsonError(503, "provider_connection_lookup_failed", "Could not route the Twitch stream event.", requestId);
        if (!connections.results?.length) return Response.json({ status: "ignored", reason: "channel_not_connected" }, { status: 202, headers: JSON_HEADERS });
        let insertedEvents = 0;
        for (const connection of connections.results) {
          const stored = await persistNormalizedProviderEvent(env.DB, connection.account_id, event);
          if (!stored.ok) return jsonError(503, "provider_event_store_unavailable", "Could not store the Twitch stream event.", requestId);
          if (stored.inserted) { insertedEvents++; await publishProviderEvent(env, connection.account_id, event); }
          const health = await env.DB.prepare(
            "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', 'healthy', NULL, ?, NULL, NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'healthy', observed_at = excluded.observed_at, detail_code = NULL",
          ).bind(crypto.randomUUID(), connection.account_id, new Date().toISOString()).run();
          if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not update Twitch provider health.", requestId);
        }
        return Response.json({ status: insertedEvents ? "accepted" : "duplicate", insertedEvents, deliveredAccounts: connections.results.length }, { headers: JSON_HEADERS });
      }
      const message = normalizeTwitchChatMessage(payload);
      if (!message) return jsonError(400, "invalid_chat_event", "Twitch chat event is missing required message fields.", requestId);
      const connections = await env.DB.prepare(
        "SELECT account_id FROM provider_connections WHERE provider = 'twitch' AND external_account_id = ? AND status = 'connected'",
      ).bind(message.channelId).all<{ account_id: string }>();
      if (!connections.success) return jsonError(503, "provider_connection_lookup_failed", "Could not route the Twitch event.", requestId);
      if (!connections.results?.length) {
        return Response.json({ status: "ignored", reason: "channel_not_connected" }, { status: 202, headers: JSON_HEADERS });
      }
      let insertedMessages = 0;
      const now = new Date().toISOString();
      for (const connection of connections.results) {
        const persisted = await persistNormalizedChatMessage(env.DB, connection.account_id, message);
        if (!persisted.ok) return jsonError(503, "chat_store_unavailable", "Could not store the Twitch chat event.", requestId);
        if (persisted.inserted) {
          insertedMessages++;
          await publishChatMessage(env, connection.account_id, message);
          await processSongRequestChatMessage(env, connection.account_id, message);
        }
        const health = await env.DB.prepare(
          "INSERT INTO integration_health (id, account_id, provider, status, viewer_count, observed_at, detail_code, viewer_count_observed_at) VALUES (?, ?, 'twitch', 'healthy', NULL, ?, NULL, NULL) ON CONFLICT(account_id, provider) DO UPDATE SET status = 'healthy', observed_at = excluded.observed_at, detail_code = NULL",
        ).bind(crypto.randomUUID(), connection.account_id, now).run();
        if (!health.success) return jsonError(503, "provider_health_update_failed", "Could not update Twitch provider health.", requestId);
      }
      return Response.json({
        status: insertedMessages > 0 ? "accepted" : "duplicate",
        deliveredAccounts: connections.results.length,
        insertedMessages,
      }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/realtime" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "WebSocket origin is not trusted.", requestId);
      if (request.headers.get("upgrade")?.toLowerCase() !== "websocket") {
        return jsonError(426, "websocket_upgrade_required", "Use a WebSocket connection.", requestId);
      }
      if (!env.CHAT_ROOM) return jsonError(503, "realtime_unavailable", "Realtime chat is not configured.", requestId);
      const roomId = env.CHAT_ROOM.idFromName(authContext.userId);
      return env.CHAT_ROOM.get(roomId).fetch(new Request("https://chat-room/connect", request));
    }

    if (url.pathname === "/api/v1/providers/youtube/poll" && request.method === "POST") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB || !env.TOKEN_ENCRYPTION_KEY || !env.YOUTUBE_CLIENT_ID || !env.YOUTUBE_CLIENT_SECRET) {
        return jsonError(503, "youtube_poll_not_configured", "YouTube credentials, token storage, and the database must be configured.", requestId);
      }

      const current = await readProviderTokens(env.DB, authContext.userId, "youtube", env.TOKEN_ENCRYPTION_KEY);
      if (!current.ok) {
        console.warn("youtube_token_read_failed", JSON.stringify({ requestId, reason: current.reason }));
        if (current.reason === "database_error") {
          return jsonError(503, "youtube_database_read_failed", "RiftPulse could not read the saved YouTube authorization from Cloudflare D1. Check database access and try again.", requestId);
        }
        if (current.reason === "token_decryption_failed") {
          return jsonError(409, "youtube_token_encryption_mismatch", "RiftPulse could not decrypt the saved YouTube authorization. The token-encryption key may have changed; reconnect YouTube after database access is restored.", requestId);
        }
        return jsonError(409, "youtube_not_connected", "No active YouTube authorization is saved for this RiftPulse account. Connect YouTube before polling live chat.", requestId);
      }
      let accessToken = current.accessToken;
      const now = new Date();
      if (!current.tokenExpiresAt || !Number.isFinite(Date.parse(current.tokenExpiresAt)) || Date.parse(current.tokenExpiresAt) <= now.getTime() + 5 * 60_000) {
        if (!current.refreshToken) return jsonError(409, "youtube_reconnect_required", "Reconnect YouTube to refresh the expired authorization.", requestId);
        try {
          const refreshResponse = await fetch("https://oauth2.googleapis.com/token", {
            method: "POST",
            headers: { "content-type": "application/x-www-form-urlencoded", accept: "application/json" },
            body: new URLSearchParams({
              client_id: env.YOUTUBE_CLIENT_ID, client_secret: env.YOUTUBE_CLIENT_SECRET,
              grant_type: "refresh_token", refresh_token: current.refreshToken,
            }),
          });
          if (!refreshResponse.ok) return jsonError(502, "youtube_token_refresh_failed", "Google could not refresh the YouTube authorization. Reconnect the provider if this continues.", requestId);
          const refreshPayload: unknown = await refreshResponse.json();
          if (!refreshPayload || typeof refreshPayload !== "object" || Array.isArray(refreshPayload)) return jsonError(502, "youtube_token_refresh_failed", "Google returned an invalid token response.", requestId);
          const token = refreshPayload as Record<string, unknown>;
          if (typeof token.access_token !== "string" || !token.access_token
            || typeof token.expires_in !== "number" || !Number.isFinite(token.expires_in) || token.expires_in <= 0) {
            return jsonError(502, "youtube_token_refresh_failed", "Google returned an invalid token response.", requestId);
          }
          accessToken = token.access_token;
          const saved = await persistProviderTokens(env.DB, {
            accountId: authContext.userId, provider: "youtube", externalAccountId: current.externalAccountId,
            displayName: current.displayName, accessToken, refreshToken: typeof token.refresh_token === "string" ? token.refresh_token : current.refreshToken,
            tokenExpiresAt: new Date(now.getTime() + token.expires_in * 1000).toISOString(), scopes: current.scopes, now,
          }, env.TOKEN_ENCRYPTION_KEY);
          if (!saved.ok) return jsonError(503, "youtube_token_store_failed", "Could not securely store refreshed YouTube credentials.", requestId);
        } catch {
          return jsonError(502, "youtube_token_refresh_failed", "Could not refresh the YouTube authorization.", requestId);
        }
      }

      try {
        const broadcastUrl = new URL("https://www.googleapis.com/youtube/v3/liveBroadcasts");
        broadcastUrl.searchParams.set("part", "snippet");
        // YouTube's liveBroadcasts.list accepts exactly ONE of broadcastStatus,
        // id, or mine. Setting both mine=true and broadcastStatus=active causes
        // a 400 incompatibleParameters response. The authenticated OAuth token
        // scopes the active broadcasts returned to the channel owner.
        broadcastUrl.searchParams.set("broadcastStatus", "active");
        broadcastUrl.searchParams.set("maxResults", "5");
        const broadcastResponse = await fetch(broadcastUrl, { headers: { authorization: "Bearer " + accessToken, accept: "application/json" } });
        if (!broadcastResponse.ok) {
          const errorPayload: unknown = await broadcastResponse.json().catch(() => null);
          const reason = youtubeApiErrorReason(errorPayload);
          const detailCode = youtubeApiDetailCode(reason, "broadcast");
          console.error("youtube_broadcast_api_error", JSON.stringify({ requestId, status: broadcastResponse.status, reason }));
          await writeYouTubeHealth(env.DB, authContext.userId, "degraded", detailCode, new Date()).catch(() => false);
          return jsonError(502, "youtube_live_broadcast_lookup_failed",
            `YouTube broadcast lookup returned HTTP ${broadcastResponse.status}${reason ? ` (${reason})` : ""}. Check YouTube Data API v3 access and quota.`, requestId);
        }
        const broadcastPayload: unknown = await broadcastResponse.json();
        const broadcastItems = broadcastPayload && typeof broadcastPayload === "object" && !Array.isArray(broadcastPayload)
          ? (broadcastPayload as Record<string, unknown>).items : null;
        const broadcast = Array.isArray(broadcastItems) ? broadcastItems.find(item => {
          if (!item || typeof item !== "object" || Array.isArray(item)) return false;
          const snippet = (item as Record<string, unknown>).snippet;
          return !!snippet && typeof snippet === "object" && !Array.isArray(snippet)
            && typeof (snippet as Record<string, unknown>).liveChatId === "string";
        }) as Record<string, unknown> | undefined : undefined;
        const snippet = broadcast && typeof broadcast.snippet === "object" && broadcast.snippet !== null && !Array.isArray(broadcast.snippet)
          ? broadcast.snippet as Record<string, unknown> : null;
        const liveChatId = typeof snippet?.liveChatId === "string" ? snippet.liveChatId : "";
        if (!liveChatId) {
          await env.DB.prepare("DELETE FROM youtube_live_chat_cursors WHERE account_id = ?").bind(authContext.userId).run();
          await writeYouTubeHealth(env.DB, authContext.userId, "degraded", "no_active_live_chat", new Date());
          return Response.json({ status: "not_live", insertedMessages: 0, insertedEvents: 0, pollAfterMs: 15_000 }, { headers: JSON_HEADERS });
        }

        const cursor = await env.DB.prepare("SELECT live_chat_id AS liveChatId, next_page_token AS nextPageToken FROM youtube_live_chat_cursors WHERE account_id = ? LIMIT 1")
          .bind(authContext.userId).first<{ liveChatId: string; nextPageToken: string | null }>();
        const pageToken = cursor?.liveChatId === liveChatId ? cursor.nextPageToken : null;
        const messagesUrl = new URL("https://www.googleapis.com/youtube/v3/liveChat/messages");
        messagesUrl.searchParams.set("liveChatId", liveChatId);
        messagesUrl.searchParams.set("part", "id,snippet,authorDetails");
        messagesUrl.searchParams.set("maxResults", "200");
        if (pageToken) messagesUrl.searchParams.set("pageToken", pageToken);
        const messagesResponse = await fetch(messagesUrl, { headers: { authorization: "Bearer " + accessToken, accept: "application/json" } });
        if (!messagesResponse.ok) {
          const errorPayload: unknown = await messagesResponse.json().catch(() => null);
          const reason = youtubeApiErrorReason(errorPayload);
          const detailCode = youtubeApiDetailCode(reason, "live_chat");
          console.error("youtube_live_chat_api_error", JSON.stringify({ requestId, status: messagesResponse.status, reason }));
          await writeYouTubeHealth(env.DB, authContext.userId, "degraded", detailCode, new Date()).catch(() => false);
          return jsonError(502, "youtube_live_chat_fetch_failed",
            `YouTube live-chat API returned HTTP ${messagesResponse.status}${reason ? ` (${reason})` : ""}. Check that Live Chat is enabled and the authorized account owns the active broadcast.`, requestId);
        }
        const messagesPayload: unknown = await messagesResponse.json();
        if (!messagesPayload || typeof messagesPayload !== "object" || Array.isArray(messagesPayload)) return jsonError(502, "youtube_live_chat_invalid_response", "YouTube returned an invalid live-chat response.", requestId);
        const payload = messagesPayload as Record<string, unknown>;
        const items = Array.isArray(payload.items) ? payload.items : [];
        const channelName = current.displayName ?? current.externalAccountId;
        let insertedMessages = 0;
        let insertedEvents = 0;
        const receivedAt = new Date();
        for (const item of items) {
          const message = normalizeYouTubeChatMessage(item, channelName, receivedAt);
          if (message) {
            const stored = await persistNormalizedChatMessage(env.DB, authContext.userId, message);
            if (!stored.ok) return jsonError(503, "youtube_chat_store_failed", "Could not store YouTube live chat.", requestId);
            if (stored.inserted) {
              insertedMessages++;
              await publishChatMessage(env, authContext.userId, message);
              await processSongRequestChatMessage(env, authContext.userId, message);
            }
            continue;
          }
          const event = normalizeYouTubeProviderEvent(item, current.externalAccountId, channelName, receivedAt);
          if (event) {
            const stored = await persistNormalizedProviderEvent(env.DB, authContext.userId, event);
            if (!stored.ok) return jsonError(503, "youtube_event_store_failed", "Could not store a YouTube stream event.", requestId);
            if (stored.inserted) { insertedEvents++; await publishProviderEvent(env, authContext.userId, event); }
          }
        }
        const nextPageToken = typeof payload.nextPageToken === "string" && payload.nextPageToken.length <= 2048 ? payload.nextPageToken : null;
        const savedCursor = await env.DB.prepare(
          "INSERT INTO youtube_live_chat_cursors (account_id, live_chat_id, next_page_token, updated_at) VALUES (?, ?, ?, ?) ON CONFLICT(account_id) DO UPDATE SET live_chat_id = excluded.live_chat_id, next_page_token = excluded.next_page_token, updated_at = excluded.updated_at WHERE youtube_live_chat_cursors.live_chat_id IS NOT excluded.live_chat_id OR youtube_live_chat_cursors.next_page_token IS NOT excluded.next_page_token",
        ).bind(authContext.userId, liveChatId, nextPageToken, receivedAt.toISOString()).run();
        if (!savedCursor.success) return jsonError(503, "youtube_cursor_store_failed", "Could not save the YouTube live-chat cursor.", requestId);
        const healthUpdated = await writeYouTubeHealth(env.DB, authContext.userId, "healthy", "live_detected", receivedAt);
        if (!healthUpdated) return jsonError(503, "youtube_health_update_failed", "Could not update YouTube provider health.", requestId);
        const pollingIntervalMillis = typeof payload.pollingIntervalMillis === "number" && Number.isFinite(payload.pollingIntervalMillis)
          ? Math.max(5_000, Math.min(300_000, payload.pollingIntervalMillis)) : 10_000;
        return Response.json({ status: "polled", insertedMessages, insertedEvents, pollAfterMs: pollingIntervalMillis }, { headers: JSON_HEADERS });
      } catch {
        return jsonError(502, "youtube_poll_failed", "YouTube live-chat polling failed.", requestId);
      }
    }


    if (url.pathname === "/api/v1/song-requests" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      const queue = await listSongRequestQueue(env.DB, authContext.userId);
      if (!queue.success) return jsonError(503, "song_request_store_unavailable", "Could not load the song-request queue.", requestId);
      return Response.json({ requests: queue.results ?? [] }, { headers: JSON_HEADERS });
    }

    const songRequestStatusMatch = url.pathname.match(/^\/api\/v1\/song-requests\/([0-9a-f-]{36})$/i);
    if (songRequestStatusMatch && request.method === "PATCH") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
      if (!body || typeof body !== "object" || Array.isArray(body)
        || Object.keys(body).length !== 1
        || !["queued", "playing", "played", "rejected"].includes(String((body as Record<string, unknown>).status))) {
        return jsonError(400, "invalid_song_request_status", "Choose queued, playing, played, or rejected.", requestId);
      }
      const status = (body as { status: "queued" | "playing" | "played" | "rejected" }).status;
      const id = songRequestStatusMatch[1];
      const existing = await env.DB.prepare(
        "SELECT id FROM song_requests WHERE id = ? AND account_id = ? AND status IN ('queued', 'playing') LIMIT 1",
      ).bind(id, authContext.userId).first<{ id: string }>();
      if (!existing) return jsonError(404, "song_request_not_found", "That song request is no longer in the active queue.", requestId);

      const now = new Date().toISOString();
      if (status === "playing") {
        const finishedPrevious = await env.DB.prepare(
          "UPDATE song_requests SET status = 'played', updated_at = ? WHERE account_id = ? AND status = 'playing' AND id <> ?",
        ).bind(now, authContext.userId, id).run();
        if (!finishedPrevious.success) return jsonError(503, "song_request_store_unavailable", "Could not advance the active song.", requestId);
      }
      const updated = await env.DB.prepare(
        "UPDATE song_requests SET status = ?, updated_at = ? WHERE id = ? AND account_id = ? AND status IN ('queued', 'playing')",
      ).bind(status, now, id, authContext.userId).run();
      if (!updated.success || (updated.meta?.changes ?? 0) !== 1) {
        return jsonError(503, "song_request_update_failed", "Could not update that song request.", requestId);
      }
      const row = await env.DB.prepare(
        "SELECT id, provider, requester_name AS requesterName, beatsaver_key AS beatsaverKey, song_name AS songName, status, result_code AS resultCode, requested_at AS createdAt FROM song_requests WHERE id = ? AND account_id = ? LIMIT 1",
      ).bind(id, authContext.userId).first<SongRequestQueueRow>();
      if (row) await publishSongRequest(env, authContext.userId, row);
      const queue = await listSongRequestQueue(env.DB, authContext.userId);
      if (!queue.success) return jsonError(503, "song_request_store_unavailable", "The request changed, but the queue could not be refreshed.", requestId);
      return Response.json({ request: row, requests: queue.results ?? [] }, { headers: JSON_HEADERS });
    }

    // Paired-device download relay. Quest reads the archive as base64 because its
    // native HTTP wrapper exposes text tasks only; cap the response to protect RAM.
    const deviceSongRequestArchiveMatch = url.pathname.match(/^\/api\/v1\/device\/song-requests\/([0-9a-f-]{36})\/archive$/i);
    if (deviceSongRequestArchiveMatch && request.method === "GET") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      const row = await env.DB.prepare(
        "SELECT beatsaver_key AS beatsaverKey, song_name AS songName FROM song_requests WHERE id = ? AND account_id = ? AND status IN ('queued', 'playing') LIMIT 1",
      ).bind(deviceSongRequestArchiveMatch[1], authContext.userId).first<{ beatsaverKey: string; songName: string }>();
      if (!row || !/^[a-fA-F0-9]{1,12}$/.test(row.beatsaverKey)) {
        return jsonError(404, "song_request_not_found", "That active song request could not be found.", requestId);
      }
      try {
        const metadataResponse = await fetch("https://api.beatsaver.com/maps/id/" + encodeURIComponent(row.beatsaverKey), {
          headers: { accept: "application/json", "user-agent": "RiftPulse/1.0 Quest song request" },
        });
        if (!metadataResponse.ok) return jsonError(502, "beatsaver_metadata_unavailable", "BeatSaver could not provide this map's metadata.", requestId);
        const metadata = await metadataResponse.json() as {
          downloadURL?: unknown;
          versions?: Array<{ downloadURL?: unknown; state?: unknown }>;
        };
        // BeatSaver's MapDetail model places downloadURL on each map version.
        // Prefer the first published version; retain a legacy top-level fallback.
        const publishedVersion = metadata.versions?.find(version =>
          version.state === "Published" && typeof version.downloadURL === "string"
        );
        const fallbackVersion = metadata.versions?.find(version =>
          typeof version.downloadURL === "string"
        );
        const archiveUrl = publishedVersion?.downloadURL ?? fallbackVersion?.downloadURL ?? metadata.downloadURL;
        if (typeof archiveUrl !== "string") return jsonError(502, "beatsaver_download_missing", "BeatSaver did not provide a download URL.", requestId);
        const downloadUrl = new URL(archiveUrl);
        if (downloadUrl.protocol !== "https:" ||
            !(downloadUrl.hostname === "cdn.beatsaver.com" || downloadUrl.hostname.endsWith(".beatsaver.com"))) {
          return jsonError(502, "beatsaver_download_untrusted", "BeatSaver returned an untrusted download host.", requestId);
        }
        const archiveResponse = await fetch(downloadUrl.toString(), {
          headers: { accept: "application/zip, application/octet-stream", "user-agent": "RiftPulse/1.0 Quest song request" },
        });
        if (!archiveResponse.ok) return jsonError(502, "beatsaver_archive_unavailable", "BeatSaver could not download this map.", requestId);
        const archive = new Uint8Array(await archiveResponse.arrayBuffer());
        if (archive.byteLength < 100 || archive.byteLength > 20 * 1024 * 1024) {
          return jsonError(413, "beatsaver_archive_size", "This map archive is too large for the Quest in-game importer (20 MiB limit).", requestId);
        }
        let binary = "";
        const chunkSize = 0x8000;
        for (let offset = 0; offset < archive.length; offset += chunkSize) {
          binary += String.fromCharCode(...archive.subarray(offset, Math.min(offset + chunkSize, archive.length)));
        }
        return Response.json({
          beatsaverKey: row.beatsaverKey,
          songName: row.songName,
          archiveBase64: btoa(binary),
          archiveBytes: archive.byteLength,
        }, { headers: JSON_HEADERS });
      } catch {
        return jsonError(502, "beatsaver_download_failed", "Could not retrieve this BeatSaver map archive.", requestId);
      }
    }
    // Paired-device actions for the in-game BSR queue. The account dashboard and
    // headset use the same status transition rules; a device may only affect its
    // own account's active queue.
    const deviceSongRequestMatch = url.pathname.match(/^\/api\/v1\/device\/song-requests\/([0-9a-f-]{36})$/i);
    if (deviceSongRequestMatch && request.method === "PATCH") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
      if (!body || typeof body !== "object" || Array.isArray(body)
        || Object.keys(body).length !== 1
        || !["playing", "rejected", "downloaded"].includes(String((body as Record<string, unknown>).status))) {
        return jsonError(400, "invalid_song_request_status", "Choose playing, rejected, or downloaded.", requestId);
      }
      const status = (body as { status: "playing" | "rejected" | "downloaded" }).status;
      const id = deviceSongRequestMatch[1];
      const existing = await env.DB.prepare(
        "SELECT id FROM song_requests WHERE id = ? AND account_id = ? AND status IN ('queued', 'playing') LIMIT 1",
      ).bind(id, authContext.userId).first<{ id: string }>();
      if (!existing) return jsonError(404, "song_request_not_found", "That song request is no longer in the active queue.", requestId);
      const now = new Date().toISOString();
      if (status === "playing") {
        const finishedPrevious = await env.DB.prepare(
          "UPDATE song_requests SET status = 'played', updated_at = ? WHERE account_id = ? AND status = 'playing' AND id <> ?",
        ).bind(now, authContext.userId, id).run();
        if (!finishedPrevious.success) return jsonError(503, "song_request_store_unavailable", "Could not advance the active song.", requestId);
      }
      const updated = await env.DB.prepare(
        "UPDATE song_requests SET status = ?, updated_at = ? WHERE id = ? AND account_id = ? AND status IN ('queued', 'playing')",
      ).bind(status, now, id, authContext.userId).run();
      if (!updated.success || (updated.meta?.changes ?? 0) !== 1) {
        return jsonError(503, "song_request_update_failed", "Could not update that song request.", requestId);
      }
      const row = await env.DB.prepare(
        "SELECT id, provider, requester_name AS requesterName, beatsaver_key AS beatsaverKey, song_name AS songName, status, result_code AS resultCode, requested_at AS createdAt FROM song_requests WHERE id = ? AND account_id = ? LIMIT 1",
      ).bind(id, authContext.userId).first<SongRequestQueueRow>();
      if (row && status !== "downloaded") await publishSongRequest(env, authContext.userId, row);
      const queue = await listSongRequestQueue(env.DB, authContext.userId);
      if (!queue.success) return jsonError(503, "song_request_store_unavailable", "The request changed, but the queue could not be refreshed.", requestId);
      return Response.json({ request: row, requests: queue.results ?? [] }, { headers: JSON_HEADERS });
    }
    if (url.pathname === "/api/v1/device/song-requests/settings" && request.method === "PATCH") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
      if (!body || typeof body !== "object" || Array.isArray(body)
        || Object.keys(body).length !== 1
        || typeof (body as Record<string, unknown>).queueOpen !== "boolean") {
        return jsonError(400, "validation_failed", "queueOpen must be a boolean.", requestId);
      }
      const now = new Date().toISOString();
      const initialized = await env.DB.prepare(
        "INSERT OR IGNORE INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, 'bsr-song-request', 1, '{}', ?)",
      ).bind(crypto.randomUUID(), authContext.userId, now).run();
      if (!initialized.success) return jsonError(503, "settings_store_unavailable", "Could not initialize BSR settings.", requestId);
      const current = await env.DB.prepare(
        "SELECT settings_json FROM module_settings WHERE account_id = ? AND module_key = 'bsr-song-request' LIMIT 1",
      ).bind(authContext.userId).first<{ settings_json: string }>();
      if (!current) return jsonError(503, "settings_store_unavailable", "Could not load BSR settings.", requestId);
      let settings: Record<string, unknown> = {};
      try {
        const parsed = JSON.parse(current.settings_json) as unknown;
        if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) settings = parsed as Record<string, unknown>;
      } catch { settings = {}; }
      settings.queueOpen = (body as { queueOpen: boolean }).queueOpen;
      const updated = await env.DB.prepare(
        "UPDATE module_settings SET settings_json = ?, updated_at = ? WHERE account_id = ? AND module_key = 'bsr-song-request'",
      ).bind(JSON.stringify(settings), now, authContext.userId).run();
      if (!updated.success) return jsonError(503, "settings_store_unavailable", "Could not save queue state.", requestId);
      return Response.json({ queueOpen: settings.queueOpen, settings }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/device/song-requests/queue" && request.method === "DELETE") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      const now = new Date().toISOString();
      const cleared = await env.DB.prepare(
        "UPDATE song_requests SET status = 'rejected', result_code = 'queue_cleared', updated_at = ? WHERE account_id = ? AND status IN ('queued', 'playing')",
      ).bind(now, authContext.userId).run();
      if (!cleared.success) return jsonError(503, "song_request_store_unavailable", "Could not clear the active queue.", requestId);
      const queue = await listSongRequestQueue(env.DB, authContext.userId);
      if (!queue.success) return jsonError(503, "song_request_store_unavailable", "The queue was cleared but could not be refreshed.", requestId);
      return Response.json({ cleared: cleared.meta?.changes ?? 0, requests: queue.results ?? [] }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/device/song-requests/blocklist" && request.method === "POST") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
      if (!body || typeof body !== "object" || Array.isArray(body)) return jsonError(400, "validation_failed", "A song key and name are required.", requestId);
      const value = body as Record<string, unknown>;
      const beatsaverKey = typeof value.beatsaverKey === "string" ? value.beatsaverKey.trim().toLowerCase() : "";
      const songName = typeof value.songName === "string" ? value.songName.trim().slice(0, 160) : "";
      if (Object.keys(value).some(key => key !== "beatsaverKey" && key !== "songName" && key !== "songRequestId")
        || !/^[a-f0-9]{1,12}$/.test(beatsaverKey) || !songName) {
        return jsonError(400, "validation_failed", "Provide a valid BeatSaver key and song name.", requestId);
      }
      if (value.songRequestId !== undefined && (typeof value.songRequestId !== "string"
        || !/^[0-9a-f-]{36}$/i.test(value.songRequestId))) {
        return jsonError(400, "validation_failed", "songRequestId must be a valid request identifier.", requestId);
      }
      const now = new Date().toISOString();
      const added = await env.DB.prepare(
        "INSERT OR IGNORE INTO song_request_blocklist (id, account_id, beatsaver_key, song_name, created_at) VALUES (?, ?, ?, ?, ?)",
      ).bind(crypto.randomUUID(), authContext.userId, beatsaverKey, songName, now).run();
      if (!added.success) return jsonError(503, "song_request_blocklist_store_unavailable", "Could not add that song to the blocklist.", requestId);
      const removed = await env.DB.prepare(
        "UPDATE song_requests SET status = 'rejected', result_code = 'song_blocklisted', updated_at = ? WHERE account_id = ? AND beatsaver_key = ? AND status IN ('queued', 'playing')",
      ).bind(now, authContext.userId, beatsaverKey).run();
      if (!removed.success) return jsonError(503, "song_request_store_unavailable", "The song was blocklisted but its active request could not be removed.", requestId);
      const blocklist = await listSongRequestBlocklist(env.DB, authContext.userId);
      if (!blocklist.success) return jsonError(503, "song_request_blocklist_store_unavailable", "The song was blocked but the list could not be refreshed.", requestId);
      return Response.json({ blocked: true, removed: removed.meta?.changes ?? 0, blocklist: blocklist.results ?? [] }, { headers: JSON_HEADERS });
    }

    const deviceSongRequestUnblockMatch = url.pathname.match(/^\/api\/v1\/device\/song-requests\/blocklist\/([a-f0-9]{1,12})$/i);
    if (deviceSongRequestUnblockMatch && request.method === "DELETE") {
      const authContext = await getDeviceAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Song-request storage is not configured.", requestId);
      const removed = await env.DB.prepare(
        "DELETE FROM song_request_blocklist WHERE account_id = ? AND beatsaver_key = ?",
      ).bind(authContext.userId, deviceSongRequestUnblockMatch[1].toLowerCase()).run();
      if (!removed.success) return jsonError(503, "song_request_blocklist_store_unavailable", "Could not remove that song from the blocklist.", requestId);
      return Response.json({ unblocked: (removed.meta?.changes ?? 0) > 0 }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/chat/messages" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Database binding is not configured.", requestId);
      const result = await env.DB.prepare(
        "SELECT * FROM (SELECT id, provider, 'chat' AS recordType, NULL AS eventKind, external_message_id AS externalMessageId, channel_id AS channelId, channel_name AS channelName, sender_id AS senderId, sender_name AS senderName, text, sent_at AS sentAt, received_at AS receivedAt, badges_json AS badgesJson FROM chat_messages WHERE account_id = ? UNION ALL SELECT id, provider, 'event' AS recordType, kind AS eventKind, external_event_id AS externalMessageId, channel_id AS channelId, channel_name AS channelName, COALESCE(actor_id, 'event') AS senderId, COALESCE(actor_name, 'Stream event') AS senderName, CASE kind WHEN 'follow' THEN 'followed the channel' WHEN 'subscription' THEN 'subscribed' WHEN 'gift' THEN 'sent ' || COALESCE(CASE WHEN quantity IS NOT NULL THEN CAST(quantity AS TEXT) || ' x ' ELSE '' END, '') || COALESCE(item_name, 'a gift') WHEN 'bits' THEN 'cheered ' || COALESCE(CAST(amount AS TEXT), '') || ' Bits' WHEN 'super_chat' THEN 'sent a Super Chat' WHEN 'donation' THEN 'donated ' || COALESCE(currency, '') || COALESCE(CAST(amount AS TEXT), '') WHEN 'like' THEN 'liked the stream' WHEN 'share' THEN 'shared the stream' WHEN 'raid' THEN 'raided the channel' WHEN 'member_join' THEN 'joined the stream' WHEN 'viewer_count' THEN 'Viewer count: ' || COALESCE(CAST(quantity AS TEXT), 'unknown') ELSE kind END || CASE WHEN message IS NOT NULL THEN ': ' || message ELSE '' END AS text, occurred_at AS sentAt, received_at AS receivedAt, '{}' AS badgesJson FROM provider_events WHERE account_id = ? AND kind != 'viewer_count') ORDER BY receivedAt DESC LIMIT 100",
      ).bind(authContext.userId, authContext.userId).all<{
        id: string; provider: string; recordType: string; eventKind: string | null; externalMessageId: string; channelId: string; channelName: string;
        senderId: string; senderName: string; text: string; sentAt: string; receivedAt: string; badgesJson: string;
      }>();
      if (!result.success) return jsonError(503, "chat_store_unavailable", "Could not load chat messages.", requestId);
      const messages = (result.results ?? []).map(row => {
        let parsed: unknown = {};
        try { parsed = JSON.parse(row.badgesJson); } catch { parsed = {}; }
        const flags = typeof parsed === "object" && parsed !== null && !Array.isArray(parsed) ? parsed as Record<string, unknown> : {};
        return {
          id: row.id, provider: row.provider, recordType: row.recordType, eventKind: row.eventKind, externalMessageId: row.externalMessageId,
          channelId: row.channelId, channelName: row.channelName, senderId: row.senderId,
          senderName: row.senderName, text: row.text, sentAt: row.sentAt, receivedAt: row.receivedAt,
          badges: { moderator: flags.moderator === true, subscriber: flags.subscriber === true, verified: flags.verified === true },
        };
      }).reverse();
      return Response.json({ messages }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/integrations/health" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Database binding is not configured.", requestId);
      const result = await env.DB.prepare(
        "SELECT provider, status, viewer_count AS viewerCount, observed_at AS observedAt, viewer_count_observed_at AS viewerCountObservedAt, detail_code AS detailCode FROM integration_health WHERE account_id = ?",
      ).bind(authContext.userId).all<{
        provider: string; status: string; viewerCount: number | null; observedAt: string;
        viewerCountObservedAt: string | null; detailCode: string | null;
      }>();
      if (!result.success) return jsonError(503, "integration_health_unavailable", "Could not load provider health.", requestId);
      // Fetch message recency with a simple grouped query. Avoid D1's unstable
      // correlated scalar-subquery plan against integration_health.
      const lastMessageRows = await env.DB.prepare(
        "SELECT provider, MAX(received_at) AS lastMessageAt FROM chat_messages WHERE account_id = ? GROUP BY provider",
      ).bind(authContext.userId).all<{ provider: string; lastMessageAt: string | null }>();
      if (!lastMessageRows.success) return jsonError(503, "integration_health_unavailable", "Could not load provider chat recency.", requestId);
      const byProvider = new Map((result.results ?? []).map(row => [row.provider, row]));
      const lastMessageByProvider = new Map((lastMessageRows.results ?? []).map(row => [row.provider, row.lastMessageAt]));
      const now = new Date();
      const providerHealth: ProviderHealthSnapshot[] = PROVIDERS.map(provider => {
        const row = byProvider.get(provider);
        if (!row) return emptyProviderHealth(provider, now);
        const state = row.status === "healthy" ? "connected"
          : row.status === "degraded" ? "degraded"
          : row.status === "disconnected" ? "disconnected" : "error";
        return {
          provider, state, observedAt: row.observedAt, lastMessageAt: lastMessageByProvider.get(provider) ?? null,
          viewerCount: row.viewerCount, viewerCountObservedAt: row.viewerCountObservedAt,
          detailCode: row.detailCode, unofficial: provider === "tiktok",
        };
      });
      return Response.json({ providers: providerHealth, viewers: aggregateViewerCounts(providerHealth, now) }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/devices" && request.method === "GET") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Database binding is not configured.", requestId);
      const devices = await env.DB.prepare(
        "SELECT id, platform, game_version AS gameVersion, mod_version AS modVersion, label, created_at AS createdAt, last_seen_at AS lastSeenAt FROM devices WHERE account_id = ? AND revoked_at IS NULL ORDER BY created_at DESC",
      ).bind(authContext.userId).all();
      if (!devices.success) return jsonError(503, "device_store_unavailable", "Could not load devices.", requestId);
      return Response.json({ devices: devices.results ?? [] }, { headers: JSON_HEADERS });
    }

    const revokeDeviceMatch = url.pathname.match(/^\/api\/v1\/devices\/([0-9a-f-]{36})$/i);
    if (revokeDeviceMatch && request.method === "DELETE") {
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Database binding is not configured.", requestId);
      const deviceId = revokeDeviceMatch[1];
      const revokedAt = new Date().toISOString();
      const results = await env.DB.batch([
        env.DB.prepare("UPDATE devices SET revoked_at = ? WHERE id = ? AND account_id = ? AND revoked_at IS NULL").bind(revokedAt, deviceId, authContext.userId),
        env.DB.prepare("UPDATE pairing_challenges SET status = 'revoked', code_digest = NULL WHERE device_id = ? AND claimed_account_id = ? AND status = 'claimed'").bind(deviceId, authContext.userId),
      ]);
      if (!results[0]?.success) return jsonError(503, "device_store_unavailable", "Could not revoke device.", requestId);
      if ((results[0]?.meta?.changes ?? 0) !== 1) return jsonError(404, "device_not_found", "Active device was not found.", requestId);
      return Response.json({ status: "revoked", deviceId }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/pairing/challenges" && request.method === "POST") {
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Local database binding is not configured.", requestId);
      if (!env.PAIRING_HMAC_KEY || env.PAIRING_HMAC_KEY.length < 32) {
        return jsonError(503, "pairing_not_configured", "Pairing security is not configured.", requestId);
      }

      let body: unknown;
      try { body = await readJson(request); }
      catch (error) {
        const message = error instanceof Error ? error.message : "invalid_json";
        if (message === "body_too_large") return jsonError(413, "body_too_large", "Request body exceeds 4 KiB.", requestId);
        return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId);
      }

      const parsed = validateCreatePairingChallenge(body);
      if (!parsed.ok) return Response.json({
        error: { code: "validation_failed", message: "Pairing challenge fields are invalid.", requestId },
        issues: parsed.issues,
      }, { status: 400, headers: JSON_HEADERS });

      const result = await createPairingChallenge(env.DB, {
        ...parsed.value, challengeId: crypto.randomUUID(), now: new Date(),
      }, env.PAIRING_HMAC_KEY);

      if (!result.ok) {
        if (result.reason === "code_conflict") return jsonError(409, "code_collision", "Choose a new five-digit code and retry.", requestId);
        if (result.reason === "too_many_active") return jsonError(429, "too_many_active_challenges", "Too many active challenges for this device.", requestId);
        return jsonError(503, "pairing_store_unavailable", "Could not store the pairing challenge.", requestId);
      }

      // Deliberately do not echo the code or its digest.
      return Response.json({
        challengeId: result.challengeId, status: "pending", expiresAt: result.expiresAt, pollAfterMs: 1500,
      }, { status: 201, headers: JSON_HEADERS });
    }

    // Quest's stripped Unity runtime does not include UploadHandlerRaw. Its native client
    // sends the validated fields as HTTPS headers so sensitive data is never placed in a URL.
    if (url.pathname === "/api/v1/pairing/challenges/create" && request.method === "GET") {
      return registerPairingChallenge({
        code: request.headers.get("x-rp-pairing-code") ?? "",
        deviceCredential: request.headers.get("x-rp-device-credential") ?? "",
        deviceId: request.headers.get("x-rp-device-id") ?? "",
        platform: request.headers.get("x-rp-platform") ?? "",
        gameVersion: request.headers.get("x-rp-game-version") ?? "",
        modVersion: request.headers.get("x-rp-mod-version") ?? "",
      }, env, requestId);
    }

    if (url.pathname === "/api/v1/pairing/resume" && request.method === "POST") {
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      if (!env.DB) return jsonError(503, "database_unavailable", "Pairing storage is not configured.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
      if (!body || typeof body !== "object" || Array.isArray(body)) {
        return jsonError(400, "validation_failed", "Resume body must be an object.", requestId);
      }
      const value = body as Record<string, unknown>;
      if (Object.keys(value).some(key => key !== "deviceId" && key !== "deviceCredential")
        || typeof value.deviceId !== "string" || !/^[0-9a-f-]{36}$/i.test(value.deviceId)
        || typeof value.deviceCredential !== "string" || !/^[0-9a-f]{64}$/i.test(value.deviceCredential)) {
        return jsonError(400, "validation_failed", "A valid device ID and credential are required.", requestId);
      }
      const credentialDigest = await digestDeviceCredential(value.deviceCredential);
      const now = new Date().toISOString();
      const challenge = await env.DB.prepare(
        `SELECT pairing_challenges.id, pairing_challenges.status, pairing_challenges.expires_at
         FROM pairing_challenges
         WHERE pairing_challenges.device_id = ? AND (
           (pairing_challenges.status = 'pending'
             AND pairing_challenges.device_credential_digest = ?
             AND pairing_challenges.expires_at > ?)
           OR (pairing_challenges.status = 'claimed' AND EXISTS (
             SELECT 1 FROM devices
             WHERE devices.id = pairing_challenges.device_id
               AND devices.credential_digest = ?
               AND devices.revoked_at IS NULL
           ))
         )
         ORDER BY CASE WHEN pairing_challenges.status = 'pending' THEN 0 ELSE 1 END, pairing_challenges.created_at DESC LIMIT 1`,
      ).bind(value.deviceId, credentialDigest, now, credentialDigest)
        .first<{ id: string; status: string; expires_at: string }>();
      if (!challenge) return jsonError(404, "pairing_session_not_found", "No active pairing session was found for this installation.", requestId);
      return Response.json({
        challengeId: challenge.id,
        status: challenge.status,
        expiresAt: challenge.expires_at,
        pollAfterMs: 1500,
      }, { headers: JSON_HEADERS });
    }

    const statusMatch = url.pathname.match(/^\/api\/v1\/pairing\/challenges\/([0-9a-f-]{36})$/i);
    if (statusMatch && request.method === "GET") {
      if (!env.DB) return jsonError(503, "database_unavailable", "Local database binding is not configured.", requestId);
      const challenge = await env.DB.prepare(
        "SELECT status, expires_at, claimed_at FROM pairing_challenges WHERE id = ? LIMIT 1",
      ).bind(statusMatch[1]).first<{ status: string; expires_at: string; claimed_at: string | null }>();
      if (!challenge) return jsonError(404, "challenge_not_found", "Pairing challenge was not found.", requestId);
      const status = challenge.status === "pending" && challenge.expires_at <= new Date().toISOString()
        ? "expired" : challenge.status;
      return Response.json({
        challengeId: statusMatch[1], status, expiresAt: challenge.expires_at,
        ...(challenge.claimed_at ? { claimedAt: challenge.claimed_at } : {}),
      }, { headers: JSON_HEADERS });
    }

    if (url.pathname === "/api/v1/pairing/claim" && request.method === "POST") {
      if (!isJson(request)) return jsonError(415, "content_type_required", "Send a JSON request body.", requestId);
      let body: unknown;
      try { body = await readJson(request); }
      catch { return jsonError(400, "invalid_json", "Request body must be valid JSON.", requestId); }
      const parsed = validateClaimPairing(body);
      if (!parsed.ok) return Response.json({
        error: { code: "validation_failed", message: "Pairing code is invalid.", requestId },
        issues: parsed.issues,
      }, { status: 400, headers: JSON_HEADERS });
      if (!env.DB || !env.PAIRING_HMAC_KEY || env.PAIRING_HMAC_KEY.length < 32) {
        return jsonError(503, "pairing_not_configured", "Pairing security is not configured.", requestId);
      }
      if (!isTrustedMutationOrigin(request, env)) return jsonError(403, "untrusted_origin", "Request origin is not trusted.", requestId);
      const authContext = await getAuthContext(request, env);
      if (!authContext.ok) return jsonError(authContext.status, authContext.code, authContext.message, requestId);

      const result = await claimPairingChallenge(env.DB, parsed.value.code, env.PAIRING_HMAC_KEY, authContext.userId, new Date());
      if (!result.ok) {
        if (result.reason === "invalid_or_expired") return jsonError(400, "invalid_or_expired_code", "The pairing code is invalid, expired, or already used.", requestId);
        return jsonError(503, "pairing_store_unavailable", "Could not claim this device.", requestId);
      }
      return Response.json({
        status: "claimed", deviceId: result.deviceId, platform: result.platform, accountId: authContext.userId,
      }, { headers: JSON_HEADERS });
    }

    if (url.pathname.startsWith("/api/")) return jsonError(404, "not_found", "API route was not found.", requestId);
    if (env.ASSETS) {
      const assetResponse = await env.ASSETS.fetch(request);
      const contentType = assetResponse.headers.get("content-type") ?? "";
      if (contentType.toLowerCase().includes("text/html")) {
        // Revalidate the SPA entry document so mobile webviews pick up new bundles.
        const headers = new Headers(assetResponse.headers);
        headers.set("content-type", "text/html; charset=utf-8");
        headers.set("cache-control", "no-store, max-age=0");
        headers.set("cdn-cache-control", "no-store");
        headers.set("pragma", "no-cache");
        return new Response(assetResponse.body, {
          status: assetResponse.status,
          statusText: assetResponse.statusText,
          headers,
        });
      }
      return assetResponse;
    }
    return new Response("Not found", { status: 404 });
  },
} satisfies { fetch(request: Request, env: Env): Promise<Response> };
