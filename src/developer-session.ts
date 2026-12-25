import type { Env } from "./env.ts";

export const DEVELOPER_SESSION_COOKIE = "riftpulse_developer_session";
export const DEVELOPER_SESSION_SECONDS = 60 * 60 * 24 * 7;

export function isDeveloperEmail(env: Env, email: string): boolean {
  const candidate = email.trim().toLowerCase();
  const allowed = (env.DEVELOPER_EMAILS ?? "").split(",").map(value => value.trim().toLowerCase()).filter(Boolean);
  return !!candidate && allowed.includes(candidate);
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

function encodeBase64Url(bytes: Uint8Array): string {
  let binary = "";
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/g, "");
}

function decodeBase64Url(value: string): Uint8Array | null {
  if (!/^[A-Za-z0-9_-]+$/.test(value)) return null;
  try {
    const base64 = value.replace(/-/g, "+").replace(/_/g, "/");
    const binary = atob(base64 + "=".repeat((4 - base64.length % 4) % 4));
    return Uint8Array.from(binary, character => character.charCodeAt(0));
  } catch {
    return null;
  }
}

async function developerSessionKey(env: Env): Promise<CryptoKey | null> {
  const secret = env.DEVELOPER_SESSION_SECRET ?? env.BETTER_AUTH_SECRET;
  if (!secret || secret.length < 32) return null;
  return crypto.subtle.importKey(
    "raw", new TextEncoder().encode(secret),
    { name: "HMAC", hash: "SHA-256" }, false, ["sign", "verify"],
  );
}

export async function createDeveloperSessionToken(env: Env, email: string): Promise<string | null> {
  const key = await developerSessionKey(env);
  if (!key) return null;
  const payload = encodeBase64Url(new TextEncoder().encode(JSON.stringify({
    email: email.trim().toLowerCase(),
    expiresAt: Date.now() + DEVELOPER_SESSION_SECONDS * 1000,
  })));
  const signature = new Uint8Array(await crypto.subtle.sign("HMAC", key, new TextEncoder().encode(payload)));
  return payload + "." + encodeBase64Url(signature);
}

export async function getDeveloperSessionEmail(request: Request, env: Env): Promise<string | null> {
  // The public launch retires email-only developer sessions. Existing users use normal sign-in or password recovery.
  if (env.PUBLIC_SIGNUP_ENABLED === "true") return null;
  const token = readCookie(request, DEVELOPER_SESSION_COOKIE);
  if (!token) return null;
  const parts = token.split(".");
  if (parts.length !== 2) return null;
  const payloadBytes = decodeBase64Url(parts[0]);
  const signature = decodeBase64Url(parts[1]);
  const key = await developerSessionKey(env);
  if (!payloadBytes || !signature || !key) return null;
  const signatureBuffer = new ArrayBuffer(signature.byteLength);
  new Uint8Array(signatureBuffer).set(signature);
  const valid = await crypto.subtle.verify("HMAC", key, signatureBuffer, new TextEncoder().encode(parts[0]));
  if (!valid) return null;
  try {
    const payload = JSON.parse(new TextDecoder().decode(payloadBytes)) as { email?: unknown; expiresAt?: unknown };
    if (typeof payload.email !== "string" || typeof payload.expiresAt !== "number" || payload.expiresAt <= Date.now()) return null;
    const email = payload.email.trim().toLowerCase();
    return isDeveloperEmail(env, email) ? email : null;
  } catch {
    return null;
  }
}

export async function ensureDeveloperAccount(env: Env, email: string): Promise<string | null> {
  if (!env.DB) return null;
  const normalizedEmail = email.trim().toLowerCase();
  const existing = await env.DB.prepare("SELECT id FROM user WHERE email = ? LIMIT 1")
    .bind(normalizedEmail).first<{ id: string }>();
  const userId = existing?.id ?? crypto.randomUUID();
  if (!existing) {
    const now = Date.now();
    const created = await env.DB.prepare(
      "INSERT OR IGNORE INTO user (id, name, email, emailVerified, createdAt, updatedAt) VALUES (?, ?, ?, 0, ?, ?)",
    ).bind(userId, normalizedEmail.split("@")[0] || normalizedEmail, normalizedEmail, now, now).run();
    if (!created.success) return null;
  }
  const confirmed = existing?.id
    ? existing
    : await env.DB.prepare("SELECT id FROM user WHERE email = ? LIMIT 1")
      .bind(normalizedEmail).first<{ id: string }>();
  if (!confirmed?.id) return null;

  const now = new Date().toISOString();
  const inserted = await env.DB.prepare(
    "INSERT OR IGNORE INTO accounts (id, status, created_at, updated_at) VALUES (?, 'active', ?, ?)",
  ).bind(confirmed.id, now, now).run();
  if (!inserted.success) return null;
  const account = await env.DB.prepare("SELECT status FROM accounts WHERE id = ? LIMIT 1")
    .bind(confirmed.id).first<{ status: string }>();
  return account?.status === "active" ? confirmed.id : null;
}

export async function getDeveloperSession(
  request: Request,
  env: Env,
): Promise<{ email: string; userId: string } | null> {
  const email = await getDeveloperSessionEmail(request, env);
  if (!email) return null;
  const userId = await ensureDeveloperAccount(env, email);
  return userId ? { email, userId } : null;
}
