import { betterAuth } from "better-auth";
import type { Env } from "./env.ts";

type AuthInstance = any;
const cache = new WeakMap<object, AuthInstance>();

async function sendPasswordResetEmail(env: Env, to: string, resetUrl: string): Promise<void> {
  if (!env.RESEND_API_KEY || !env.RESEND_FROM_EMAIL) {
    throw new Error("Password-reset email delivery is not configured for this environment.");
  }
  const safeUrl = resetUrl.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
  const response = await fetch("https://api.resend.com/emails", {
    method: "POST",
    headers: { authorization: `Bearer ${env.RESEND_API_KEY}`, "content-type": "application/json" },
    body: JSON.stringify({
      from: env.RESEND_FROM_EMAIL,
      to: [to],
      subject: "Reset your RiftPulse password",
      text: `A password reset was requested for your RiftPulse account. Use this one-time link to choose a new password: ${resetUrl}\n\nIf you did not request this, ignore this email.`,
      html: `<p>A password reset was requested for your RiftPulse account.</p><p><a href="${safeUrl}">Choose a new password</a></p><p>If you did not request this, ignore this email.</p>`,
    }),
  });
  const payload = await response.json().catch(() => null) as { id?: string; message?: string; name?: string } | null;
  if (!response.ok || !payload?.id) {
    throw new Error(payload?.message || payload?.name || `Resend rejected the message (HTTP ${response.status}).`);
  }
}

export function createAuth(env: Env): AuthInstance | null {
  if (!env.DB || !env.BETTER_AUTH_SECRET || env.BETTER_AUTH_SECRET.length < 32) return null;

  const baseURL = env.APP_BASE_URL ?? "http://127.0.0.1:5173";
  const isLocal = baseURL.startsWith("http://localhost:") || baseURL.startsWith("http://127.0.0.1:");
  const configuredOrigins = (env.TRUSTED_ORIGINS ?? baseURL).split(",").map(value => value.trim()).filter(Boolean);

  let isAllowedRemotePreview = false;
  try {
    const origin = new URL(baseURL);
    isAllowedRemotePreview = env.ALLOW_REMOTE_DEV_AUTH === "true"
      && origin.protocol === "https:"
      && origin.hostname.endsWith(".workers.dev")
      && !origin.username
      && !origin.password
      && origin.pathname === "/"
      && !origin.search
      && !origin.hash
      && configuredOrigins.length === 1
      && configuredOrigins[0] === origin.origin;
  } catch {
    isAllowedRemotePreview = false;
  }
  let isCanonicalProductionDomain = false;
  try {
    const origin = new URL(baseURL);
    isCanonicalProductionDomain = origin.protocol === "https:"
      && (origin.hostname === "riftpulse.me" || origin.hostname === "app.riftpulse.me")
      && origin.pathname === "/"
      && !origin.username && !origin.password && !origin.search && !origin.hash
      && configuredOrigins.includes(origin.origin);
  } catch {
    isCanonicalProductionDomain = false;
  }
  if (!isLocal && !isAllowedRemotePreview && !isCanonicalProductionDomain) return null;

  const key = env.DB as object;
  const cached = cache.get(key);
  if (cached) return cached;

  const googleClientId = env.GOOGLE_CLIENT_ID ?? env.YOUTUBE_CLIENT_ID;
  const googleClientSecret = env.GOOGLE_CLIENT_SECRET ?? env.YOUTUBE_CLIENT_SECRET;

  const auth = betterAuth({
    appName: "RiftPulse",
    baseURL,
    secret: env.BETTER_AUTH_SECRET,
    trustedOrigins: configuredOrigins,
    socialProviders: googleClientId && googleClientSecret ? {
      google: {
        clientId: googleClientId,
        clientSecret: googleClientSecret,
        prompt: "select_account",
        requireEmailVerification: true,
      },
    } : undefined,
    account: {
      accountLinking: {
        enabled: true,
        trustedProviders: ["google"],
      },
    },
    advanced: {
      database: { generateId: "uuid" },
      useSecureCookies: !isLocal,
      trustedProxyHeaders: true,
      ipAddress: {
        ipAddressHeaders: ["cf-connecting-ip", "x-forwarded-for"],
      },
    },
    // Pass the native D1-shaped binding directly. Better Auth then selects its
    // D1 adapter and D1-safe index introspector instead of generic SQLite PRAGMAs.
    database: env.DB as never,
    emailAndPassword: {
      enabled: true,
      disableSignUp: true,
      minPasswordLength: 8,
      maxPasswordLength: 128,
      requireEmailVerification: false,
      resetPasswordTokenExpiresIn: 60 * 60,
      revokeSessionsOnPasswordReset: true,
      onPasswordReset: async ({ user }: { user: { id: string } }) => {
        // Better Auth completes the credential update before invoking this hook.
        // Confirm the user record exists; the next browser request also verifies sign-in.
        const account = await env.DB!.prepare(
          "SELECT id, email FROM user WHERE id = ? LIMIT 1",
        ).bind(user.id).first<{ id: string; email: string }>();
        if (!account?.id || !account.email) throw new Error("Password reset did not persist to the user database.");
      },
      sendResetPassword: async ({ user, url }: { user: { email: string }; url: string }) => {
        await sendPasswordResetEmail(env, user.email, url);
      },
    },
    session: {
      expiresIn: 60 * 60 * 24 * 7,
      updateAge: 60 * 60 * 24,
    },
    rateLimit: { enabled: true },
    user: {
      validateUserInfo: ({ user, source }) => {
        if (source.oauth?.providerId !== "google") return;
        const approvedEmails = (env.DEVELOPER_EMAILS ?? "")
          .split(",")
          .map((value) => value.trim().toLowerCase())
          .filter(Boolean);
        const email = typeof user.email === "string" ? user.email.trim().toLowerCase() : "";
        if (!approvedEmails.includes(email)) {
          return {
            error: "developer_access_required",
            errorDescription: "This Google account is not approved for the RiftPulse developer preview.",
          };
        }
      },
    },
    databaseHooks: {
      user: {
        create: {
          before: async (user) => {
            // Google sign-in may provision accounts, but only the private preview
            // allowlist may create an account through this API.
            const approvedEmails = (env.DEVELOPER_EMAILS ?? "")
              .split(",")
              .map((value) => value.trim().toLowerCase())
              .filter(Boolean);
            if (!approvedEmails.includes(user.email.trim().toLowerCase())) {
              return false;
            }
            return { data: user };
          },
          after: async (user) => {
            const now = new Date().toISOString();
            const result = await env.DB!.prepare(
              "INSERT OR IGNORE INTO accounts (id, status, created_at, updated_at) VALUES (?, 'active', ?, ?)",
            ).bind(user.id, now, now).run();
            if (!result.success) throw new Error("Could not initialize RiftPulse account profile.");
          },
        },
      },
    },
  });

  cache.set(key, auth as AuthInstance);
  return auth;
}
