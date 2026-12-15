import type { Env } from "./env.ts";
import { createAuth } from "./auth.ts";
import { getDeveloperSession } from "./developer-session.ts";

import {
  AUDIO_LIMITS, AUDIO_EVENT_KINDS, AUDIO_PROVIDERS, DEFAULT_AUDIO_CONFIG, applyAudioTierLimits, applyAudioTtsPassLimits, inspectWav, sanitizeAudioConfig,
} from "../packages/shared/src/audio-config.ts";

const JSON_HEADERS = {
  "content-type": "application/json; charset=utf-8",
  "cache-control": "no-store",
};
const MAX_GLOBAL_CLASS_A = 700_000;
const MAX_GLOBAL_CLASS_B = 7_000_000;
const MAX_GLOBAL_STORED_BYTES = 8 * 1024 * 1024 * 1024;

function json(status: number, value: unknown): Response {
  return Response.json(value, { status, headers: JSON_HEADERS });
}
function error(status: number, code: string, message: string, requestId: string): Response {
  return json(status, { error: { code, message, requestId } });
}
function isTrustedOrigin(request: Request, env: Env): boolean {
  const origin = request.headers.get("origin");
  if (!origin) return false;
  const allowed = (env.TRUSTED_ORIGINS ?? env.APP_BASE_URL ?? "")
    .split(",").map(value => value.trim()).flatMap(value => {
      try { return [new URL(value).origin]; } catch { return []; }
    });
  return allowed.includes(origin);
}
/**
 * Resolve the signed-in browser account using the same auth service that handles
 * /api/auth/* for the website. The Cloudflare Worker intentionally does not keep
 * a second Better Auth signing secret; it validates the forwarded session cookie
 * against the connected Railway API instead.
 */
export async function resolveAudioAccountId(request: Request, env: Env): Promise<string | null> {
  // Private dashboard login uses a signed, allowlisted developer cookie rather than a Better Auth session.
  // Resolve that account first so its in-game audio settings and preview queue are authorized.
  const developerSession = await getDeveloperSession(request, env);
  if (developerSession) return developerSession.userId;

  const localAuth = createAuth(env);
  if (localAuth) {
    const session = await localAuth.api.getSession({ headers: request.headers });
    return typeof session?.user?.id === "string" ? session.user.id : null;
  }

  if (!env.RAILWAY_API_URL || !request.headers.get("cookie")) return null;
  try {
    const upstreamUrl = new URL("/api/auth/get-session", env.RAILWAY_API_URL);
    const headers = new Headers();
    headers.set("cookie", request.headers.get("cookie")!);
    const host = request.headers.get("host") || new URL(env.APP_BASE_URL || "https://app.riftpulse.me").host;
    headers.set("x-forwarded-host", host);
    headers.set("x-forwarded-proto", "https");
    const origin = request.headers.get("origin");
    if (origin) headers.set("origin", origin);
    const response = await fetch(new Request(upstreamUrl, {
      method: "GET",
      headers,
      redirect: "manual",
      cache: "no-store",
    }));
    if (!response.ok) return null;
    const session = await response.json().catch(() => null) as { user?: { id?: unknown } } | null;
    return typeof session?.user?.id === "string" && session.user.id.length > 0
      ? session.user.id
      : null;
  } catch {
    return null;
  }
}

async function deviceAccount(request: Request, env: Env): Promise<string | null> {
  if (!env.DB) return null;
  const bearer = request.headers.get("authorization") ?? "";
  const match = bearer.match(/^Bearer ([0-9a-f]{64})$/i);
  if (!match) return null;
  const digestBytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(match[1].toLowerCase()));
  const digest = Array.from(new Uint8Array(digestBytes), byte => byte.toString(16).padStart(2, "0")).join("");
  const row = await env.DB.prepare(
    "SELECT devices.account_id AS accountId FROM devices JOIN accounts ON accounts.id = devices.account_id WHERE devices.credential_digest = ? AND devices.revoked_at IS NULL AND accounts.status = 'active' LIMIT 1",
  ).bind(digest).first<{ accountId: string }>();
  return row?.accountId ?? null;
}
function monthKey(): string {
  return new Date().toISOString().slice(0, 7);
}
function safeName(value: string): string {
  const clean = value.normalize("NFKC").replace(/[^\p{L}\p{N} ._()-]/gu, "").trim().slice(0, 64);
  return clean || "RiftPulse sound";
}
async function getTier(env: Env, accountId: string): Promise<"free" | "premium"> {
  if (!env.DB) return "free";
  const row = await env.DB.prepare(
    "SELECT tier, status FROM account_entitlements WHERE account_id = ? LIMIT 1",
  ).bind(accountId).first<{ tier: string; status: string }>();
  return row?.tier === "premium" && row.status === "active" ? "premium" : "free";
}
async function hasActiveTtsPass(env: Env, accountId: string): Promise<boolean> {
  if (!env.DB) return false;
  const now = new Date().toISOString();
  const pass = await env.DB.prepare(
    "SELECT id FROM account_passes WHERE account_id = ? AND pass_key = 'tts_24h' AND status = 'active' AND starts_at <= ? AND expires_at > ? ORDER BY expires_at DESC LIMIT 1",
  ).bind(accountId, now, now).first<{ id: string }>();
  return !!pass;
}
function effectiveLimits(tier: "free" | "premium", hasTtsPass: boolean) {
  const base = AUDIO_LIMITS[tier];
  if (tier === "premium" || !hasTtsPass) return base;
  const premium = AUDIO_LIMITS.premium;
  return {
    ...base,
    maxTtsChars: premium.maxTtsChars,
    minTtsCooldownMs: premium.minTtsCooldownMs,
    minTtsRate: premium.minTtsRate,
    maxTtsRate: premium.maxTtsRate,
    maxBlockedWords: premium.maxBlockedWords,
  };
}
function applyAccountAudioLimits(config: ReturnType<typeof getConfig> extends Promise<infer T> ? T : never,
  tier: "free" | "premium", hasTtsPass: boolean) {
  return tier === "premium" ? applyAudioTierLimits(config, "premium")
    : hasTtsPass ? applyAudioTtsPassLimits(config) : applyAudioTierLimits(config, "free");
}
async function getConfig(env: Env, accountId: string) {
  if (!env.DB) return DEFAULT_AUDIO_CONFIG;
  const row = await env.DB.prepare(
    "SELECT config_json AS configJson FROM audio_settings WHERE account_id = ? LIMIT 1",
  ).bind(accountId).first<{ configJson: string }>();
  if (!row?.configJson) return DEFAULT_AUDIO_CONFIG;
  try { return sanitizeAudioConfig(JSON.parse(row.configJson)) ?? DEFAULT_AUDIO_CONFIG; }
  catch { return DEFAULT_AUDIO_CONFIG; }
}
async function listAssets(env: Env, accountId: string) {
  const result = await env.DB!.prepare(
    "SELECT id, name, mime_type AS mimeType, bytes, duration_ms AS durationMs, sha256, created_at AS createdAt FROM audio_assets WHERE account_id = ? ORDER BY created_at DESC",
  ).bind(accountId).all<{
    id: string; name: string; mimeType: string; bytes: number; durationMs: number; sha256: string; createdAt: string;
  }>();
  return result.success ? result.results ?? [] : null;
}
async function recordGlobalOperation(env: Env, kind: "class_a" | "class_b"): Promise<boolean> {
  if (!env.DB) return false;
  const month = monthKey();
  const column = kind === "class_a" ? "class_a_ops" : "class_b_ops";
  const cap = kind === "class_a" ? MAX_GLOBAL_CLASS_A : MAX_GLOBAL_CLASS_B;
  const result = await env.DB.prepare(
    `INSERT INTO audio_global_monthly_usage (month_key, class_a_ops, class_b_ops) VALUES (?, ?, ?) ON CONFLICT(month_key) DO UPDATE SET ${column} = ${column} + 1 WHERE ${column} < ? RETURNING ${column} AS currentValue`,
  ).bind(month, kind === "class_a" ? 1 : 0, kind === "class_b" ? 1 : 0, cap).first<{ currentValue: number }>();
  return !!result;
}
async function recordAccountUpload(env: Env, accountId: string, cap: number): Promise<boolean> {
  if (!env.DB) return false;
  const result = await env.DB.prepare(
    "INSERT INTO audio_monthly_usage (account_id, month_key, uploads) VALUES (?, ?, 1) ON CONFLICT(account_id, month_key) DO UPDATE SET uploads = uploads + 1 WHERE uploads < ? RETURNING uploads",
  ).bind(accountId, monthKey(), cap).first<{ uploads: number }>();
  return !!result;
}
async function recordAccountOperation(env: Env, accountId: string, tier: "free" | "premium", kind: "class_a" | "class_b"): Promise<boolean> {
  if (!env.DB) return false;
  const column = kind === "class_a" ? "class_a_ops" : "class_b_ops";
  const cap = kind === "class_a"
    ? (tier === "premium" ? 4000 : 100)
    : (tier === "premium" ? 40000 : 8000);
  const initialA = kind === "class_a" ? 1 : 0;
  const initialB = kind === "class_b" ? 1 : 0;
  const result = await env.DB.prepare(
    `INSERT INTO audio_monthly_usage (account_id, month_key, uploads, class_a_ops, class_b_ops) VALUES (?, ?, 0, ?, ?) ON CONFLICT(account_id, month_key) DO UPDATE SET ${column} = ${column} + 1 WHERE ${column} < ? RETURNING ${column} AS currentValue`,
  ).bind(accountId, monthKey(), initialA, initialB, cap).first<{ currentValue: number }>();
  return !!result;
}
function wavResponse(bytes: ArrayBuffer, etag?: string): Response {
  const headers = new Headers({
    "content-type": "audio/wav",
    "cache-control": "private, no-store",
    "x-content-type-options": "nosniff",
    "content-disposition": "inline",
  });
  if (etag) headers.set("etag", etag);
  return new Response(bytes, { status: 200, headers });
}
/** Handles private account/device audio routes before the general Railway API proxy. */
export async function handleAudioRequest(request: Request, env: Env, requestId: string): Promise<Response | null> {
  const url = new URL(request.url);
  const path = url.pathname;
  const isDevicePath = path === "/api/v1/device/audio/config" || path === "/api/v1/device/audio/tts-preview" || path.startsWith("/api/v1/device/audio/assets/");
  const isAccountPath = path === "/api/v1/audio" || path === "/api/v1/audio/config" || path === "/api/v1/audio/tts-preview" || path === "/api/v1/audio/sound-preview"
    || path === "/api/v1/audio/assets" || path.startsWith("/api/v1/audio/assets/");
  if (!isDevicePath && !isAccountPath) return null;
  if (!env.DB) return error(503, "database_unavailable", "Audio settings storage is unavailable.", requestId);

  if (isDevicePath) {
    const accountId = await deviceAccount(request, env);
    if (!accountId) return error(401, "device_authentication_required", "A valid paired-device credential is required.", requestId);
    if (path === "/api/v1/device/audio/tts-preview" && request.method === "POST") {
      const current = await env.DB.prepare(
        "SELECT settings_json FROM module_settings WHERE account_id = ? AND module_key = 'tts-sound-alerts' LIMIT 1",
      ).bind(accountId).first<{ settings_json: string }>();
      let settings: Record<string, unknown> = {};
      try {
        const parsed = current?.settings_json ? JSON.parse(current.settings_json) as unknown : {};
        if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) settings = parsed as Record<string, unknown>;
      } catch { settings = {}; }
      const previewId = crypto.randomUUID();
      settings.webTtsPreviewId = previewId;
      const now = new Date().toISOString();
      const saved = await env.DB.prepare(
        "INSERT INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, 'tts-sound-alerts', 1, ?, ?) ON CONFLICT(account_id, module_key) DO UPDATE SET settings_json = excluded.settings_json, updated_at = excluded.updated_at",
      ).bind(crypto.randomUUID(), accountId, JSON.stringify(settings), now).run();
      if (!saved.success) return error(503, "tts_preview_request_failed", "Could not send the TTS preview to the website.", requestId);
      return json(200, { requested: true, previewId });
    }
    if (path === "/api/v1/device/audio/config" && request.method === "PATCH") {
      const body = await request.json().catch(() => null) as {
        feature?: unknown; enabled?: unknown; settings?: unknown; event?: unknown;
      } | null;
      if (!body || (body.feature !== "tts" && body.feature !== "soundAlerts")) {
        return error(400, "invalid_audio_feature_setting", "Choose TTS or sound alerts.", requestId);
      }
      const feature = body.feature;
      const settings = body.settings && typeof body.settings === "object" && !Array.isArray(body.settings)
        ? body.settings as Record<string, unknown> : undefined;
      if (body.enabled !== undefined && typeof body.enabled !== "boolean") {
        return error(400, "invalid_audio_feature_setting", "The enabled setting must be a boolean.", requestId);
      }
      if (body.settings !== undefined && !settings) {
        return error(400, "invalid_audio_feature_setting", "Audio settings must be an object.", requestId);
      }
      const current = await getConfig(env, accountId);
      let next = {
        ...current,
        defaults: { ...current.defaults },
        platformOverrides: { ...current.platformOverrides },
      };
      if (typeof body.enabled === "boolean") {
        if (feature === "tts") {
          next.defaults.tts = { ...next.defaults.tts, enabled: body.enabled };
        } else {
          next.defaults.soundAlerts = { ...next.defaults.soundAlerts, enabled: body.enabled };
        }
        for (const provider of ["twitch", "youtube", "tiktok"] as const) {
          const override = next.platformOverrides[provider];
          if (!override) continue;
          if (feature === "tts" && override.tts) {
            next.platformOverrides[provider] = {
              ...override,
              tts: { ...override.tts, enabled: body.enabled },
            };
          } else if (feature === "soundAlerts" && override.soundAlerts) {
            next.platformOverrides[provider] = {
              ...override,
              soundAlerts: { ...override.soundAlerts, enabled: body.enabled },
            };
          }
        }
      }
      if (settings) {
        const allowedKeys = feature === "tts"
          ? ["rate", "pitch", "volume"] : ["volume"];
        const unexpected = Object.keys(settings).some(key => !allowedKeys.includes(key));
        if (unexpected || Object.values(settings).some(value =>
          typeof value !== "number" || !Number.isFinite(value) || value < 0 || value > 2)) {
          return error(400, "invalid_audio_feature_setting", "Only valid numeric audio settings can be updated.", requestId);
        }
        if (feature === "tts") {
          const patch: Partial<typeof next.defaults.tts> = {};
          if (typeof settings.rate === "number") patch.rate = Math.max(0.5, Math.min(2, settings.rate));
          if (typeof settings.pitch === "number") patch.pitch = Math.max(0.5, Math.min(2, settings.pitch));
          if (typeof settings.volume === "number") patch.volume = Math.max(0, Math.min(1, settings.volume));
          next.defaults.tts = { ...next.defaults.tts, ...patch };
        } else if (typeof settings.volume === "number") {
          const volume = Math.max(0, Math.min(1, settings.volume));
          if (typeof body.event === "string") {
            const eventKey = body.event as keyof typeof next.defaults.soundAlerts.events;
            if (!(eventKey in next.defaults.soundAlerts.events)) {
              return error(400, "invalid_audio_feature_setting", "Choose a supported sound alert event.", requestId);
            }
            const mapping = next.defaults.soundAlerts.events[eventKey];
            next.defaults.soundAlerts = {
              ...next.defaults.soundAlerts,
              events: {
                ...next.defaults.soundAlerts.events,
                [eventKey]: { ...mapping, volume },
              },
            };
          } else {
            next.defaults.soundAlerts = { ...next.defaults.soundAlerts, volume };
          }
        }
      }
      if (body.enabled === undefined && !settings) {
        return error(400, "invalid_audio_feature_setting", "Provide an enabled value or numeric audio settings.", requestId);
      }
      if (body.event !== undefined && (feature !== "soundAlerts" || typeof body.event !== "string")) {
        return error(400, "invalid_audio_feature_setting", "Per-event volume changes must target a sound-alert event.", requestId);
      }
      const sanitized = sanitizeAudioConfig(next);
      if (!sanitized) return error(400, "invalid_audio_config", "Audio settings could not be validated.", requestId);
      const [tier, hasTtsPass] = await Promise.all([
        getTier(env, accountId), hasActiveTtsPass(env, accountId),
      ]);
      const limited = applyAccountAudioLimits(sanitized, tier, hasTtsPass);
      const stored = await env.DB.prepare(
        "INSERT INTO audio_settings (account_id, config_json, updated_at) VALUES (?, ?, ?) ON CONFLICT(account_id) DO UPDATE SET config_json = excluded.config_json, updated_at = excluded.updated_at",
      ).bind(accountId, JSON.stringify(limited), new Date().toISOString()).run();
      if (!stored.success) return error(503, "audio_settings_save_failed", "Could not save the audio setting.", requestId);
      return json(200, { ok: true, config: limited });
    }
    if (request.method !== "GET") return error(405, "method_not_allowed", "This audio route only supports GET and feature updates.", requestId);
    const [tier, hasTtsPass] = await Promise.all([getTier(env, accountId), hasActiveTtsPass(env, accountId)]);
    if (path === "/api/v1/device/audio/config") {
      const [config, assets, moduleSetting] = await Promise.all([
        getConfig(env, accountId),
        listAssets(env, accountId),
        env.DB.prepare("SELECT enabled, settings_json AS settingsJson FROM module_settings WHERE account_id = ? AND module_key = 'tts-sound-alerts' LIMIT 1")
          .bind(accountId).first<{ enabled: number; settingsJson: string }>(),
      ]);
      if (!assets) return error(503, "audio_asset_store_unavailable", "Could not load audio assets.", requestId);
      let moduleSettings: Record<string, unknown> = {};
      try {
        const parsed = moduleSetting?.settingsJson ? JSON.parse(moduleSetting.settingsJson) as unknown : {};
        if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) moduleSettings = parsed as Record<string, unknown>;
      } catch { moduleSettings = {}; }
      return json(200, {
        config: applyAccountAudioLimits(config, tier, hasTtsPass),
        assets, tier, hasTtsPass, limits: effectiveLimits(tier, hasTtsPass),
        moduleEnabled: moduleSetting ? moduleSetting.enabled === 1 : true,
        deviceTtsPreviewId: typeof moduleSettings.deviceTtsPreviewId === "string" ? moduleSettings.deviceTtsPreviewId : null,
        deviceSoundPreviewId: typeof moduleSettings.deviceSoundPreviewId === "string" ? moduleSettings.deviceSoundPreviewId : null,
        deviceSoundPreviewProvider: typeof moduleSettings.deviceSoundPreviewProvider === "string" ? moduleSettings.deviceSoundPreviewProvider : "default",
        deviceSoundPreviewEventKind: typeof moduleSettings.deviceSoundPreviewEventKind === "string" ? moduleSettings.deviceSoundPreviewEventKind : null,
        storageAvailable: !!env.AUDIO_BUCKET,
      });
    }
    const match = /^\/api\/v1\/device\/audio\/assets\/([0-9a-f-]{36})$/i.exec(path);
    if (!match) return error(404, "audio_asset_not_found", "The requested sound was not found.", requestId);
    const asset = await env.DB.prepare(
      "SELECT object_key AS objectKey, sha256 FROM audio_assets WHERE id = ? AND account_id = ? LIMIT 1",
    ).bind(match[1], accountId).first<{ objectKey: string; sha256: string }>();
    if (!asset) return error(404, "audio_asset_not_found", "The requested sound was not found.", requestId);
    if (!env.AUDIO_BUCKET) return error(503, "audio_storage_unavailable", "Audio storage is not configured.", requestId);
    if (!await recordAccountOperation(env, accountId, tier, "class_b"))
      return error(429, "audio_download_limit_reached", `Your ${tier} plan has reached its monthly sound-download allowance.`, requestId);
    if (!await recordGlobalOperation(env, "class_b")) return error(503, "audio_storage_capacity_reached", "The shared audio download allowance is temporarily full.", requestId);
    const stored = await env.AUDIO_BUCKET.get(asset.objectKey);
    if (!stored) return error(404, "audio_asset_missing", "The uploaded sound is no longer available.", requestId);
    if (url.searchParams.get("encoding") === "base64") {
      const bytes = new Uint8Array(await new Response(stored.body).arrayBuffer());
      let binary = "";
      for (let offset = 0; offset < bytes.length; offset += 0x8000) {
        binary += String.fromCharCode(...bytes.subarray(offset, Math.min(offset + 0x8000, bytes.length)));
      }
      return json(200, { contentBase64: btoa(binary), sha256: asset.sha256, bytes: bytes.length });
    }
    const headers = new Headers({
      "content-type": "audio/wav",
      "cache-control": "private, max-age=3600, immutable",
      "x-content-type-options": "nosniff",
      "content-length": String(stored.size),
      etag: asset.sha256,
    });
    return new Response(stored.body, { headers });
  }

  const accountId = await resolveAudioAccountId(request, env);
  if (!accountId) return error(401, "authentication_required", "Your RiftPulse sign-in session could not be verified for audio settings. Refresh the page and try again.", requestId);
  if (path === "/api/v1/audio/tts-preview" && request.method === "POST") {
    if (!isTrustedOrigin(request, env)) return error(403, "untrusted_origin", "This origin is not allowed to request an in-game TTS preview.", requestId);
    const current = await env.DB.prepare(
      "SELECT settings_json FROM module_settings WHERE account_id = ? AND module_key = 'tts-sound-alerts' LIMIT 1",
    ).bind(accountId).first<{ settings_json: string }>();
    let settings: Record<string, unknown> = {};
    try {
      const parsed = current?.settings_json ? JSON.parse(current.settings_json) as unknown : {};
      if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) settings = parsed as Record<string, unknown>;
    } catch { settings = {}; }
    const previewId = crypto.randomUUID();
    settings.deviceTtsPreviewId = previewId;
    const saved = await env.DB.prepare(
      "INSERT INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, 'tts-sound-alerts', 1, ?, ?) ON CONFLICT(account_id, module_key) DO UPDATE SET settings_json = excluded.settings_json, updated_at = excluded.updated_at",
    ).bind(crypto.randomUUID(), accountId, JSON.stringify(settings), new Date().toISOString()).run();
    if (!saved.success) return error(503, "tts_preview_request_failed", "Could not send the TTS preview to your paired game.", requestId);
    return json(200, { requested: true, previewId, destination: "paired-game" });
  }
  if (path === "/api/v1/audio/sound-preview" && request.method === "POST") {
    if (!isTrustedOrigin(request, env)) return error(403, "untrusted_origin", "This origin is not allowed to request an in-game sound preview.", requestId);
    const body = await request.json().catch(() => null) as { provider?: unknown; eventKind?: unknown } | null;
    const provider = body?.provider;
    const eventKind = body?.eventKind;
    if (typeof provider !== "string" || (provider !== "default" && !AUDIO_PROVIDERS.includes(provider as typeof AUDIO_PROVIDERS[number])) ||
        typeof eventKind !== "string" || !AUDIO_EVENT_KINDS.includes(eventKind as typeof AUDIO_EVENT_KINDS[number])) {
      return error(400, "invalid_sound_preview", "Choose a valid platform and event type for the sound preview.", requestId);
    }
    const moduleSetting = await env.DB.prepare(
      "SELECT enabled, settings_json AS settingsJson FROM module_settings WHERE account_id = ? AND module_key = 'tts-sound-alerts' LIMIT 1",
    ).bind(accountId).first<{ enabled: number; settingsJson: string }>();
    if (moduleSetting && moduleSetting.enabled !== 1)
      return error(409, "audio_module_disabled", "Enable TTS & Sound Alerts in the in-game module settings before testing sounds.", requestId);
    const config = await getConfig(env, accountId);
    const override = provider === "default" ? undefined : config.platformOverrides[provider as typeof AUDIO_PROVIDERS[number]];
    const sounds = override?.soundAlerts
      ? { ...config.defaults.soundAlerts, ...override.soundAlerts, events: { ...config.defaults.soundAlerts.events, ...override.soundAlerts.events } }
      : config.defaults.soundAlerts;
    const mapping = sounds.events[eventKind as typeof AUDIO_EVENT_KINDS[number]];
    if (!mapping?.assetId) return error(400, "sound_asset_not_selected", "Choose an uploaded sound for this event before previewing it.", requestId);
    let settings: Record<string, unknown> = {};
    try {
      const parsed = moduleSetting?.settingsJson ? JSON.parse(moduleSetting.settingsJson) as unknown : {};
      if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) settings = parsed as Record<string, unknown>;
    } catch { settings = {}; }
    const previewId = crypto.randomUUID();
    settings.deviceSoundPreviewId = previewId;
    settings.deviceSoundPreviewProvider = provider;
    settings.deviceSoundPreviewEventKind = eventKind;
    const saved = await env.DB.prepare(
      "INSERT INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, 'tts-sound-alerts', 1, ?, ?) ON CONFLICT(account_id, module_key) DO UPDATE SET settings_json = excluded.settings_json, updated_at = excluded.updated_at",
    ).bind(crypto.randomUUID(), accountId, JSON.stringify(settings), new Date().toISOString()).run();
    if (!saved.success) return error(503, "sound_preview_request_failed", "Could not send the sound preview to your paired game.", requestId);
    return json(200, { requested: true, previewId, destination: "paired-game" });
  }
  const [tier, hasTtsPass] = await Promise.all([getTier(env, accountId), hasActiveTtsPass(env, accountId)]);
  const limits = effectiveLimits(tier, hasTtsPass);

  if (path === "/api/v1/audio" && request.method === "GET") {
    const month = monthKey();
    const [config, assets, usage, monthly, moduleSetting] = await Promise.all([
      getConfig(env, accountId),
      listAssets(env, accountId),
      env.DB.prepare("SELECT COUNT(*) AS assetCount, COALESCE(SUM(bytes), 0) AS usedBytes FROM audio_assets WHERE account_id = ?")
        .bind(accountId).first<{ assetCount: number; usedBytes: number }>(),
      env.DB.prepare("SELECT uploads, class_a_ops AS classAOperations, class_b_ops AS classBDownloads FROM audio_monthly_usage WHERE account_id = ? AND month_key = ?")
        .bind(accountId, month).first<{ uploads: number; classAOperations: number; classBDownloads: number }>(),
      env.DB.prepare("SELECT enabled, settings_json AS settingsJson FROM module_settings WHERE account_id = ? AND module_key = 'tts-sound-alerts' LIMIT 1")
        .bind(accountId).first<{ enabled: number; settingsJson: string }>(),
    ]);
    if (!assets || !usage) return error(503, "audio_store_unavailable", "Could not load audio settings.", requestId);
    let moduleSettings: Record<string, unknown> = {};
    try {
      const parsed = moduleSetting?.settingsJson ? JSON.parse(moduleSetting.settingsJson) as unknown : {};
      if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) moduleSettings = parsed as Record<string, unknown>;
    } catch { moduleSettings = {}; }
    return json(200, {
      config: applyAccountAudioLimits(config, tier, hasTtsPass), assets, tier, hasTtsPass, limits, storageAvailable: !!env.AUDIO_BUCKET,
      moduleEnabled: moduleSetting ? moduleSetting.enabled === 1 : true,
      webTtsPreviewId: typeof moduleSettings.webTtsPreviewId === "string" ? moduleSettings.webTtsPreviewId : null,
      usage: {
        assetCount: usage.assetCount, usedBytes: usage.usedBytes,
        uploads: monthly?.uploads ?? 0,
        classAOperations: monthly?.classAOperations ?? 0,
        classBDownloads: monthly?.classBDownloads ?? 0,
      },
    });
  }
  if (path === "/api/v1/audio/config" && request.method === "GET") {
    const [config, moduleSetting] = await Promise.all([
      getConfig(env, accountId),
      env.DB.prepare("SELECT enabled, settings_json AS settingsJson FROM module_settings WHERE account_id = ? AND module_key = 'tts-sound-alerts' LIMIT 1")
        .bind(accountId).first<{ enabled: number; settingsJson: string }>(),
    ]);
    let moduleSettings: Record<string, unknown> = {};
    try {
      const parsed = moduleSetting?.settingsJson ? JSON.parse(moduleSetting.settingsJson) as unknown : {};
      if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) moduleSettings = parsed as Record<string, unknown>;
    } catch { moduleSettings = {}; }
    return json(200, {
      config: applyAccountAudioLimits(config, tier, hasTtsPass),
      moduleEnabled: moduleSetting ? moduleSetting.enabled === 1 : true,
      webTtsPreviewId: typeof moduleSettings.webTtsPreviewId === "string" ? moduleSettings.webTtsPreviewId : null,
    });
  }

  if (path === "/api/v1/audio/config" && request.method === "PUT") {
    if (!isTrustedOrigin(request, env)) return error(403, "untrusted_origin", "This origin is not allowed to update audio settings.", requestId);
    const body = await request.json().catch(() => null);
    const sanitizedConfig = sanitizeAudioConfig(body);
    if (!sanitizedConfig) return error(400, "invalid_audio_config", "Audio settings are invalid. Refresh the page and try again.", requestId);
    const config = applyAccountAudioLimits(sanitizedConfig, tier, hasTtsPass);
    const result = await env.DB.prepare(
      "INSERT INTO audio_settings (account_id, config_json, updated_at) VALUES (?, ?, ?) ON CONFLICT(account_id) DO UPDATE SET config_json = excluded.config_json, updated_at = excluded.updated_at",
    ).bind(accountId, JSON.stringify(config), new Date().toISOString()).run();
    if (!result.success) return error(503, "audio_settings_save_failed", "Could not save audio settings.", requestId);
    return json(200, { ok: true, config, updatedAt: new Date().toISOString() });
  }

  if (path === "/api/v1/audio/assets" && request.method === "POST") {
    if (!isTrustedOrigin(request, env)) return error(403, "untrusted_origin", "This origin is not allowed to upload sounds.", requestId);
    if (!env.AUDIO_BUCKET) return error(503, "audio_storage_unavailable", "Cloud audio storage is not configured yet.", requestId);
    const declaredLength = Number(request.headers.get("content-length") ?? "0");
    if (declaredLength > limits.maxFileBytes + 128 * 1024) return error(413, "audio_file_too_large", `Your ${tier} plan allows files up to ${Math.round(limits.maxFileBytes / 1024 / 1024)} MB.`, requestId);
    const form = await request.formData().catch(() => null);
    const file = form?.get("file");
    if (!(file instanceof File)) return error(400, "audio_file_required", "Choose a WAV sound file to upload.", requestId);
    if (file.size < 44 || file.size > limits.maxFileBytes) return error(413, "audio_file_too_large", `Your ${tier} plan allows files up to ${Math.round(limits.maxFileBytes / 1024 / 1024)} MB.`, requestId);
    const bytes = new Uint8Array(await file.arrayBuffer());
    const wav = inspectWav(bytes, limits.maxDurationMs);
    if (!wav) return error(415, "audio_format_not_supported", `Upload a PCM 16-bit WAV file no longer than ${Math.ceil(limits.maxDurationMs / 1000)} seconds.`, requestId);

    const usage = await env.DB.prepare(
      "SELECT asset_count AS assetCount, used_bytes AS usedBytes FROM audio_storage_usage WHERE account_id = ? LIMIT 1",
    ).bind(accountId).first<{ assetCount: number; usedBytes: number }>();
    if (!usage || usage.assetCount >= limits.maxAssets || usage.usedBytes + bytes.length > limits.maxStorageBytes)
      return error(409, "audio_storage_limit_reached", "Your " + tier + " plan allows " + limits.maxAssets + " sounds and " + Math.round(limits.maxStorageBytes / 1024 / 1024) + " MB of custom audio.", requestId);
    const globalUsage = await env.DB.prepare(
      "SELECT total_bytes AS totalBytes FROM audio_global_storage_usage WHERE id = 1 LIMIT 1",
    ).first<{ totalBytes: number }>();
    if (!globalUsage || globalUsage.totalBytes + bytes.length > MAX_GLOBAL_STORED_BYTES)
      return error(503, "audio_storage_capacity_reached", "RiftPulse has reached its shared audio storage safety limit. Try again later.", requestId);

    if (!await recordAccountUpload(env, accountId, limits.uploadsPerMonth))
      return error(429, "audio_monthly_upload_limit_reached", "Your " + tier + " plan has reached its monthly upload allowance.", requestId);
    if (!await recordAccountOperation(env, accountId, tier, "class_a")) {
      await env.DB.prepare("UPDATE audio_monthly_usage SET uploads = MAX(0, uploads - 1) WHERE account_id = ? AND month_key = ?")
        .bind(accountId, monthKey()).run();
      return error(429, "audio_operation_limit_reached", "Your " + tier + " plan has reached its monthly sound-storage operation allowance.", requestId);
    }
    if (!await recordGlobalOperation(env, "class_a")) {
      await env.DB.prepare("UPDATE audio_monthly_usage SET uploads = MAX(0, uploads - 1) WHERE account_id = ? AND month_key = ?")
        .bind(accountId, monthKey()).run();
      return error(503, "audio_storage_capacity_reached", "RiftPulse has reached its monthly storage operation safety limit. Try again next month.", requestId);
    }
    const id = crypto.randomUUID();
    const objectKey = `${accountId}/${id}.wav`;
    const digest = await crypto.subtle.digest("SHA-256", bytes);
    const sha256 = Array.from(new Uint8Array(digest), item => item.toString(16).padStart(2, "0")).join("");
    const name = safeName(form?.get("name")?.toString() ?? file.name.replace(/\.wav$/i, ""));
    try {
      await env.AUDIO_BUCKET.put(objectKey, bytes, {
        httpMetadata: { contentType: "audio/wav", cacheControl: "private, max-age=3600, immutable" },
        customMetadata: { accountId, assetId: id, sha256 },
      });
    } catch {
      await env.DB.prepare("UPDATE audio_monthly_usage SET uploads = MAX(0, uploads - 1) WHERE account_id = ? AND month_key = ?")
        .bind(accountId, monthKey()).run();
      return error(503, "audio_upload_failed", "Cloud storage could not save this sound. No asset was created.", requestId);
    }
    let registered = false;
    try {
      const inserted = await env.DB.prepare(
        "INSERT INTO audio_assets (id, account_id, object_key, name, mime_type, bytes, duration_ms, sha256, created_at) VALUES (?, ?, ?, ?, 'audio/wav', ?, ?, ?, ?)",
      ).bind(id, accountId, objectKey, name, bytes.length, wav.durationMs, sha256, new Date().toISOString()).run();
      registered = inserted.success;
    } catch {
      registered = false;
    }
    if (!registered) {
      await env.AUDIO_BUCKET.delete(objectKey).catch(() => undefined);
      await env.DB.prepare("UPDATE audio_monthly_usage SET uploads = MAX(0, uploads - 1) WHERE account_id = ? AND month_key = ?")
        .bind(accountId, monthKey()).run();
      return error(409, "audio_storage_limit_reached", "Your audio allowance was reached while the upload was processing. The temporary file was removed.", requestId);
    }
    return json(201, { id, name, mimeType: "audio/wav", bytes: bytes.length, durationMs: wav.durationMs, sha256, tier, limits });
  }

  const contentMatch = /^\/api\/v1\/audio\/assets\/([0-9a-f-]{36})\/content$/i.exec(path);
  if (contentMatch && request.method === "GET") {
    const asset = await env.DB.prepare(
      "SELECT object_key AS objectKey, sha256 FROM audio_assets WHERE id = ? AND account_id = ? LIMIT 1",
    ).bind(contentMatch[1], accountId).first<{ objectKey: string; sha256: string }>();
    if (!asset) return error(404, "audio_asset_not_found", "The requested sound was not found.", requestId);
    if (!env.AUDIO_BUCKET) return error(503, "audio_storage_unavailable", "Cloud audio storage is unavailable.", requestId);
    if (!await recordAccountOperation(env, accountId, tier, "class_b"))
      return error(429, "audio_download_limit_reached", `Your ${tier} plan has reached its monthly sound-download allowance.`, requestId);
    if (!await recordGlobalOperation(env, "class_b")) return error(503, "audio_storage_capacity_reached", "The shared audio download allowance is temporarily full.", requestId);
    const stored = await env.AUDIO_BUCKET.get(asset.objectKey);
    if (!stored) return error(404, "audio_asset_missing", "The uploaded sound is no longer available.", requestId);
    return new Response(stored.body, {
      headers: {
        "content-type": "audio/wav", "cache-control": "private, no-store",
        "x-content-type-options": "nosniff", "content-length": String(stored.size), etag: asset.sha256,
      },
    });
  }

  const deleteMatch = /^\/api\/v1\/audio\/assets\/([0-9a-f-]{36})$/i.exec(path);
  if (deleteMatch && request.method === "DELETE") {
    if (!isTrustedOrigin(request, env)) return error(403, "untrusted_origin", "This origin is not allowed to delete sounds.", requestId);
    const asset = await env.DB.prepare(
      "SELECT object_key AS objectKey, bytes FROM audio_assets WHERE id = ? AND account_id = ? LIMIT 1",
    ).bind(deleteMatch[1], accountId).first<{ objectKey: string; bytes: number }>();
    if (!asset) return error(404, "audio_asset_not_found", "The requested sound was not found.", requestId);
    if (!env.AUDIO_BUCKET) return error(503, "audio_storage_unavailable", "Cloud audio storage is unavailable.", requestId);
    try { await env.AUDIO_BUCKET.delete(asset.objectKey); }
    catch { return error(503, "audio_delete_failed", "Cloud storage could not delete this sound. Try again.", requestId); }
    const removed = await env.DB.prepare(
      "DELETE FROM audio_assets WHERE id = ? AND account_id = ?",
    ).bind(deleteMatch[1], accountId).run();
    if (!removed.success) return error(503, "audio_asset_delete_failed", "The sound file was removed but its metadata could not be cleared. Contact support.", requestId);

    const settingsRow = await env.DB.prepare(
      "SELECT config_json AS configJson FROM audio_settings WHERE account_id = ? LIMIT 1",
    ).bind(accountId).first<{ configJson: string }>();
    if (settingsRow?.configJson) {
      try {
        const config = JSON.parse(settingsRow.configJson) as Record<string, any>;
        const clearSounds = (sounds: any) => {
          for (const mapping of Object.values(sounds?.events ?? {}) as any[])
            if (mapping?.assetId === deleteMatch[1]) mapping.assetId = null;
        };
        clearSounds(config.defaults?.soundAlerts);
        for (const override of Object.values(config.platformOverrides ?? {}) as any[])
          clearSounds(override?.soundAlerts);
        await env.DB.prepare("UPDATE audio_settings SET config_json = ?, updated_at = ? WHERE account_id = ?")
          .bind(JSON.stringify(config), new Date().toISOString(), accountId).run();
      } catch {
        return error(503, "audio_settings_cleanup_failed", "The sound was deleted, but saved assignments need to be refreshed.", requestId);
      }
    }
    return json(200, { ok: true });
  }

  return error(405, "method_not_allowed", "This audio route does not support that method.", requestId);
}
