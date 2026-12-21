/** Minimal structural types for the D1 operations used by this Worker. */
export interface D1Meta { changes?: number; duration?: number; last_row_id?: number; }
export interface D1Result<T = Record<string, unknown>> {
  success: boolean; results?: T[]; meta?: D1Meta; error?: string;
}
export interface D1PreparedStatement {
  bind(...values: unknown[]): D1PreparedStatement;
  first<T = Record<string, unknown>>(columnName?: string): Promise<T | null>;
  all<T = Record<string, unknown>>(): Promise<D1Result<T>>;
  run<T = Record<string, unknown>>(): Promise<D1Result<T>>;
}
export interface D1Database {
  prepare(query: string): D1PreparedStatement;
  batch<T = unknown>(statements: D1PreparedStatement[]): Promise<D1Result<T>[]>;
  exec(query: string): Promise<{ count: number; duration: number }>;
}
export interface Env {
  DB?: D1Database;
  AUDIO_BUCKET?: {
    put(key: string, value: ArrayBuffer | ArrayBufferView, options?: { httpMetadata?: { contentType?: string; cacheControl?: string }; customMetadata?: Record<string, string> }): Promise<unknown>;
    get(key: string): Promise<{ body: ReadableStream; size: number; etag?: string } | null>;
    delete(key: string): Promise<void>;
  };
  CHAT_ROOM?: { idFromName(name: string): unknown; get(id: unknown): { fetch(request: Request): Promise<Response> } };
  ASSETS?: { fetch(request: Request): Promise<Response> };
  /** Set with a local-only .dev.vars file or Wrangler secret; never commit the value. */
  PAIRING_HMAC_KEY?: string;
  /** Separate Better Auth signing key. Never reuse the pairing key. */
  BETTER_AUTH_SECRET?: string;
  /** Shared HMAC key for allowlisted developer-email sessions across Cloudflare and Railway. */
  DEVELOPER_SESSION_SECRET?: string;
  /** Resend API key; configure as a Railway secret. */
  RESEND_API_KEY?: string;
  /** Verified sender identity on the Resend domain, e.g. RiftPulse <no-reply@riftpulse.me>. */
  RESEND_FROM_EMAIL?: string;
  /** Explicit opt-in for temporary authentication on the isolated HTTPS workers.dev preview only. */
  ALLOW_REMOTE_DEV_AUTH?: string;
  /** Permit the dedicated dev.riftpulse.me hostname without opening production auth origins. */
  ALLOW_DEV_DOMAIN_AUTH?: string;
  /** Twitch OAuth application client ID. */
  TWITCH_CLIENT_ID?: string;
  /** Twitch OAuth application client secret; never commit the value. */
  TWITCH_CLIENT_SECRET?: string;
  /** Exact registered Twitch OAuth callback URI. */
  TWITCH_REDIRECT_URI?: string;
  /** Twitch EventSub webhook HMAC secret; never commit the value. */
  TWITCH_EVENTSUB_SECRET?: string;
  /** Google OAuth web client ID for YouTube read-only access. */
  YOUTUBE_CLIENT_ID?: string;
  /** Google OAuth web client secret; never commit the value. */
  YOUTUBE_CLIENT_SECRET?: string;
  /** Exact registered Google OAuth callback URI. */
  YOUTUBE_REDIRECT_URI?: string;
  /** HMAC secret shared only with the isolated unofficial TikTok LIVE connector bridge. */
  TIKTOK_CONNECTOR_INGEST_SECRET?: string;
  /** In-process Railway bridge control; configured only by the Node API host. */
  TIKTOK_RECONNECT?: (accountId: string) => Promise<boolean>;
  /** Base64-encoded 32-byte AES-256-GCM key for provider tokens; never commit the value. */
  TOKEN_ENCRYPTION_KEY?: string;
  /** Optional upstream Railway API origin; Cloudflare forwards /api/* while keeping the browser same-origin. */
  RAILWAY_API_URL?: string;
  /** Canonical base URL for auth redirects and cookies. */
  APP_BASE_URL?: string;
  /** Paddle API key; store as a Cloudflare Worker secret. */
  PADDLE_API_KEY?: string;
  /** Paddle notification destination signing secret; store as a Worker secret. */
  PADDLE_WEBHOOK_SECRET?: string;
  /** Paddle client-side token; safe to return to the authenticated pricing page. */
  PADDLE_CLIENT_TOKEN?: string;
  /** "sandbox" or "live". Must match the API key, client-side token, catalog prices, and webhook destination. */
  PADDLE_ENV?: string;
  /** Recurring monthly RiftPulse Premium price ID from the Paddle catalog. */
  PADDLE_PREMIUM_PRICE_ID?: string;
  /** Recurring yearly RiftPulse Premium price ID from the Paddle catalog. */
  PADDLE_PREMIUM_YEARLY_PRICE_ID?: string;
  /** One-time 24-hour TTS access price ID from the Paddle catalog. */
  PADDLE_TTS_24H_PRICE_ID?: string;
  /** Google OAuth web client ID for private developer sign-in; store as a Worker secret. */
  GOOGLE_CLIENT_ID?: string;
  /** Google OAuth web client secret for private developer sign-in; store as a Worker secret. */
  GOOGLE_CLIENT_SECRET?: string;
  /** Comma-separated email addresses allowed into the private developer preview. */
  DEVELOPER_EMAILS?: string;
  /** Comma-separated exact trusted browser origins. */
  TRUSTED_ORIGINS?: string;
  /** Explicitly enables public email/password account registration. Defaults to disabled. */
  PUBLIC_SIGNUP_ENABLED?: string;
}
