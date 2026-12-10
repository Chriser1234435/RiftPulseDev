import type { Env } from "./env.ts";
import { createAuth } from "./auth.ts";
import { getDeveloperSession } from "./developer-session.ts";

const HEADERS = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" };
const PREMIUM_OFFER = "premium_monthly";
const PREMIUM_YEARLY_OFFER = "premium_yearly";
const TTS_PASS_OFFER = "tts_24h";

type PaddlePrice = {
  id: string;
  status?: string;
  unit_price?: { amount?: string; currency_code?: string };
  billing_cycle?: { interval?: string; frequency?: number };
};
type PaddleDiscount = {
  id: string;
  status: string;
  enabled_for_checkout: boolean;
  code: string | null;
  restrict_to: string[] | null;
  usage_limit: number | null;
  times_used: number;
  expires_at: string | null;
};

function json(status: number, value: unknown): Response {
  return Response.json(value, { status, headers: HEADERS });
}
function trustedOrigin(request: Request, env: Env): boolean {
  const origin = request.headers.get("origin");
  if (!origin) return false;
  return (env.TRUSTED_ORIGINS ?? env.APP_BASE_URL ?? "").split(",").some(value => {
    try { return new URL(value.trim()).origin === origin; } catch { return false; }
  });
}
async function signedInAccount(request: Request, env: Env): Promise<string | null> {
  const developerSession = await getDeveloperSession(request, env);
  if (developerSession) return developerSession.userId;
  const auth = createAuth(env);
  if (!auth) return null;
  const session = await auth.api.getSession({ headers: request.headers });
  return session?.user?.id ?? null;
}
function appBase(env: Env): string {
  return (env.APP_BASE_URL ?? "https://app.riftpulse.me").replace(/\/+$/, "");
}
function paddleApiBase(env: Env): string {
  return env.PADDLE_ENV === "live" ? "https://api.paddle.com" : "https://sandbox-api.paddle.com";
}
async function paddleRequest(
  env: Env,
  endpoint: string,
  init: RequestInit = {},
): Promise<Record<string, unknown> | null> {
  if (!env.PADDLE_API_KEY) return null;
  const headers = new Headers(init.headers);
  headers.set("authorization", "Bearer " + env.PADDLE_API_KEY);
  headers.set("accept", "application/json");
  if (init.body !== undefined) headers.set("content-type", "application/json");
  const response = await fetch(paddleApiBase(env) + endpoint, { ...init, headers });
  const result = await response.json().catch(() => null) as Record<string, unknown> | null;
  if (!response.ok) {
    const error = result?.error && typeof result.error === "object" ? result.error as Record<string, unknown> : {};
    console.warn("paddle_api_request_failed", JSON.stringify({ endpoint, status: response.status, code: error.code ?? null, type: error.type ?? null }));
  }
  return response.ok ? result : null;
}
function dataObject(value: Record<string, unknown> | null): Record<string, unknown> | null {
  return value && value.data && typeof value.data === "object" && !Array.isArray(value.data)
    ? value.data as Record<string, unknown> : null;
}
function itemPriceIds(value: Record<string, unknown>): string[] {
  if (!Array.isArray(value.items)) return [];
  return value.items.flatMap(item => {
    if (!item || typeof item !== "object") return [];
    const row = item as Record<string, unknown>;
    if (typeof row.price_id === "string") return [row.price_id];
    if (row.price && typeof row.price === "object" && typeof (row.price as Record<string, unknown>).id === "string") {
      return [(row.price as Record<string, unknown>).id as string];
    }
    return [];
  });
}
function customData(value: Record<string, unknown>): Record<string, unknown> {
  return value.custom_data && typeof value.custom_data === "object" && !Array.isArray(value.custom_data)
    ? value.custom_data as Record<string, unknown> : {};
}
function hex(bytes: Uint8Array): string {
  return Array.from(bytes, byte => byte.toString(16).padStart(2, "0")).join("");
}
export async function verifyPaddleSignature(payload: string, header: string, secret: string): Promise<boolean> {
  const fields = header.split(";").map(value => value.trim());
  const timestampText = fields.find(value => value.startsWith("ts="))?.slice(3);
  const timestamp = Number(timestampText);
  const signatures = fields.filter(value => value.startsWith("h1=")).map(value => value.slice(3));
  if (!Number.isInteger(timestamp) || signatures.length === 0 || Math.abs(Date.now() / 1000 - timestamp) > 5) return false;
  const key = await crypto.subtle.importKey(
    "raw", new TextEncoder().encode(secret), { name: "HMAC", hash: "SHA-256" }, false, ["sign"],
  );
  const signed = new TextEncoder().encode(timestampText + ":" + payload);
  const expected = hex(new Uint8Array(await crypto.subtle.sign("HMAC", key, signed)));
  return signatures.some(signature => {
    if (signature.length !== expected.length) return false;
    let difference = 0;
    for (let i = 0; i < expected.length; i++) difference |= signature.charCodeAt(i) ^ expected.charCodeAt(i);
    return difference === 0;
  });
}
export function parsePaddlePrice(
  result: Record<string, unknown> | null,
  priceId: string,
  expected: "premium_monthly" | "premium_yearly" | "tts_24h",
): { id: string; amount: string; currencyCode: string; interval: string | null; formatted: string } | null {
  if (!result || result.id !== priceId || result.status !== "active"
    || !result.unit_price || typeof result.unit_price !== "object") return null;
  const unit = result.unit_price as Record<string, unknown>;
  const amount = typeof unit.amount === "string" && /^\d+$/.test(unit.amount) ? unit.amount : "";
  const currencyCode = typeof unit.currency_code === "string" ? unit.currency_code : "";
  const numeric = Number(amount);
  if (!amount || !/^[A-Z]{3}$/.test(currencyCode) || !Number.isSafeInteger(numeric) || numeric < 0) return null;

  const cycle = result.billing_cycle && typeof result.billing_cycle === "object"
    ? result.billing_cycle as Record<string, unknown> : null;
  if (expected === "premium_monthly"
    ? cycle?.interval !== "month" || cycle.frequency !== 1
    : expected === "premium_yearly"
      ? cycle?.interval !== "year" || cycle.frequency !== 1
      : cycle !== null) return null;

  try {
    const formatter = new Intl.NumberFormat("en-US", { style: "currency", currency: currencyCode });
    const fractionDigits = formatter.resolvedOptions().maximumFractionDigits ?? 2;
    // Paddle amounts are expressed in the currency's lowest denomination.
    const formatted = formatter.format(numeric / (10 ** fractionDigits));
    const interval = typeof cycle?.interval === "string" ? cycle.interval : null;
    return { id: priceId, amount, currencyCode, interval, formatted };
  } catch {
    return null;
  }
}
async function readPrice(env: Env, priceId: string | undefined, expected: "premium_monthly" | "premium_yearly" | "tts_24h") {
  if (!priceId) return null;
  const result = dataObject(await paddleRequest(env, "/prices/" + encodeURIComponent(priceId)));
  return parsePaddlePrice(result, priceId, expected);
}
async function entitlementState(env: Env, accountId: string) {
  const [entitlement, passRows] = await Promise.all([
    env.DB?.prepare(
      "SELECT tier, status, external_customer_id AS customerId, external_subscription_id AS subscriptionId FROM account_entitlements WHERE account_id = ? LIMIT 1",
    ).bind(accountId).first<{ tier: string; status: string; customerId: string | null; subscriptionId: string | null }>(),
    env.DB?.prepare(
      "SELECT id, pass_key AS passKey, starts_at AS startsAt, expires_at AS expiresAt FROM account_passes WHERE account_id = ? AND status = 'active' AND starts_at <= ? AND expires_at > ? ORDER BY expires_at",
    ).bind(accountId, new Date().toISOString(), new Date().toISOString()).all<{
      id: string; passKey: string; startsAt: string; expiresAt: string;
    }>(),
  ]);
  const passes = passRows?.success ? passRows.results ?? [] : [];
  const tier = entitlement?.tier === "premium" && entitlement.status === "active" ? "premium" : "free";
  return {
    tier: tier as "free" | "premium",
    subscriptionStatus: entitlement?.status ?? "free",
    billingPortalReady: !!entitlement?.customerId,
    hasSubscription: !!entitlement?.subscriptionId,
    passes,
    hasTtsPass: passes.some(pass => pass.passKey === TTS_PASS_OFFER),
  };
}
async function billingCatalog(request: Request, env: Env, requestId: string): Promise<Response> {
  if (request.method !== "GET") return json(405, { error: { code: "method_not_allowed", message: "Use GET to load billing options.", requestId } });
  const accountId = await signedInAccount(request, env);
  if (!accountId) return json(401, { error: { code: "authentication_required", message: "Sign in to view your RiftPulse plan.", requestId } });
  if (!env.DB) return json(503, { error: { code: "database_unavailable", message: "Billing storage is unavailable.", requestId } });
  const [premium, premiumYearly, ttsPass, state] = await Promise.all([
    readPrice(env, env.PADDLE_PREMIUM_PRICE_ID, PREMIUM_OFFER),
    readPrice(env, env.PADDLE_PREMIUM_YEARLY_PRICE_ID, PREMIUM_YEARLY_OFFER),
    readPrice(env, env.PADDLE_TTS_24H_PRICE_ID, TTS_PASS_OFFER),
    entitlementState(env, accountId),
  ]);
  const checkoutInfrastructureReady = !!env.PADDLE_API_KEY && !!env.PADDLE_CLIENT_TOKEN && !!env.PADDLE_WEBHOOK_SECRET;
  const checks = {
    apiKeyConfigured: !!env.PADDLE_API_KEY,
    clientTokenConfigured: !!env.PADDLE_CLIENT_TOKEN,
    webhookSecretConfigured: !!env.PADDLE_WEBHOOK_SECRET,
    premiumPriceIdConfigured: !!env.PADDLE_PREMIUM_PRICE_ID,
    premiumPriceVerified: !!premium,
    premiumMonthlyPriceIdConfigured: !!env.PADDLE_PREMIUM_PRICE_ID,
    premiumMonthlyPriceVerified: !!premium,
    premiumYearlyPriceIdConfigured: !!env.PADDLE_PREMIUM_YEARLY_PRICE_ID,
    premiumYearlyPriceVerified: !!premiumYearly,
    ttsPassPriceIdConfigured: !!env.PADDLE_TTS_24H_PRICE_ID,
    ttsPassPriceVerified: !!ttsPass,
  };
  const premiumMonthlyReady = checkoutInfrastructureReady && checks.premiumMonthlyPriceVerified;
  const premiumYearlyReady = checkoutInfrastructureReady && checks.premiumYearlyPriceVerified;
  const ttsPassReady = checkoutInfrastructureReady && checks.ttsPassPriceVerified;
  const billingReady = premiumMonthlyReady && premiumYearlyReady && ttsPassReady;
  return json(200, {
    provider: "paddle",
    environment: env.PADDLE_ENV === "live" ? "live" : "sandbox",
    clientToken: env.PADDLE_CLIENT_TOKEN ?? null,
    billingReady,
    premiumMonthlyReady,
    premiumYearlyReady,
    ttsPassReady,
    checks,
    webhookEndpoint: appBase(env) + "/api/v1/billing/paddle/webhook",
    webhookEvents: [
      "transaction.completed",
      "subscription.created",
      "subscription.activated",
      "subscription.updated",
      "subscription.canceled",
      "subscription.past_due",
      "subscription.paused",
      "subscription.resumed",
      "subscription.trialing",
    ],
    prices: { premium, premiumMonthly: premium, premiumYearly, ttsPass },
    ...state,
  });
}
async function findDiscount(env: Env, code: string, priceId: string): Promise<string | null> {
  const result = await paddleRequest(env, "/discounts?code=" + encodeURIComponent(code) + "&status=active");
  const rows = Array.isArray(result?.data) ? result.data as PaddleDiscount[] : [];
  const discount = rows.find(item =>
    item.status === "active" && item.enabled_for_checkout && item.code?.toUpperCase() === code.toUpperCase()
    && (!item.restrict_to || item.restrict_to.length === 0 || item.restrict_to.includes(priceId))
    && (!item.usage_limit || item.times_used < item.usage_limit)
    && (!item.expires_at || Date.parse(item.expires_at) > Date.now())
  );
  return discount?.id ?? null;
}
async function createCheckout(request: Request, env: Env, requestId: string): Promise<Response> {
  if (request.method !== "POST") return json(405, { error: { code: "method_not_allowed", message: "Use POST to start checkout.", requestId } });
  if (!trustedOrigin(request, env)) return json(403, { error: { code: "untrusted_origin", message: "This origin is not allowed to start checkout.", requestId } });
  const accountId = await signedInAccount(request, env);
  if (!accountId) return json(401, { error: { code: "authentication_required", message: "Sign in before purchasing access.", requestId } });
  if (!env.DB || !env.PADDLE_API_KEY || !env.PADDLE_CLIENT_TOKEN || !env.PADDLE_WEBHOOK_SECRET) {
    return json(503, { error: { code: "billing_not_configured", message: "Paddle billing has not been approved and configured yet.", requestId } });
  }
  const body = await request.json().catch(() => null) as Record<string, unknown> | null;
  const offer = body?.offer;
  if (offer !== PREMIUM_OFFER && offer !== PREMIUM_YEARLY_OFFER && offer !== TTS_PASS_OFFER) {
    return json(400, { error: { code: "invalid_offer", message: "Choose a supported RiftPulse offer.", requestId } });
  }
  const priceId = offer === PREMIUM_OFFER ? env.PADDLE_PREMIUM_PRICE_ID
    : offer === PREMIUM_YEARLY_OFFER ? env.PADDLE_PREMIUM_YEARLY_PRICE_ID
      : env.PADDLE_TTS_24H_PRICE_ID;
  if (!priceId) return json(503, { error: { code: "price_not_configured", message: "This offer is not available yet.", requestId } });
  const state = await entitlementState(env, accountId);
  if ((offer === PREMIUM_OFFER || offer === PREMIUM_YEARLY_OFFER) && state.tier === "premium") {
    return json(409, { error: { code: "premium_already_active", message: "Premium is already active on this account.", requestId } });
  }
  if (offer === TTS_PASS_OFFER && state.tier === "premium") {
    return json(409, { error: { code: "tts_access_included_with_premium", message: "Premium already includes expanded TTS access.", requestId } });
  }
  let discountId: string | null = null;
  const discountCode = typeof body?.discountCode === "string" ? body.discountCode.trim() : "";
  if (discountCode) {
    if (!/^[A-Za-z0-9]{1,32}$/.test(discountCode)) {
      return json(400, { error: { code: "invalid_discount_code", message: "Enter a valid promo code.", requestId } });
    }
    discountId = await findDiscount(env, discountCode, priceId);
    if (!discountId) return json(400, { error: { code: "discount_not_valid", message: "That promo code is invalid, expired, already used up, or not valid for this offer.", requestId } });
  }
  const transactionBody: Record<string, unknown> = {
    items: [{ price_id: priceId, quantity: 1 }],
    collection_mode: "automatic",
    checkout: { url: appBase(env) + "/pricing?payment=complete&offer=" + encodeURIComponent(offer) },
    custom_data: {
      riftpulse_account_id: accountId,
      riftpulse_offer_key: offer,
      riftpulse_schema_version: 1,
    },
  };
  if (discountId) transactionBody.discount_id = discountId;
  const response = await paddleRequest(env, "/transactions", {
    method: "POST", body: JSON.stringify(transactionBody),
  });
  const transaction = dataObject(response);
  const checkout = transaction?.checkout && typeof transaction.checkout === "object"
    ? transaction.checkout as Record<string, unknown> : null;
  const checkoutUrl = typeof checkout?.url === "string" ? checkout.url : "";
  let parsedUrl: URL;
  try { parsedUrl = new URL(checkoutUrl); }
  catch { return json(502, { error: { code: "checkout_session_failed", message: "Paddle could not create a checkout link. Try again later.", requestId } }); }
  if (parsedUrl.origin !== new URL(appBase(env)).origin || parsedUrl.pathname !== "/pricing"
    || parsedUrl.searchParams.get("_ptxn") !== transaction?.id) {
    return json(502, { error: { code: "checkout_url_untrusted", message: "Paddle returned an unexpected checkout link.", requestId } });
  }
  return json(200, { checkoutUrl: parsedUrl.toString() });
}
async function createPortal(request: Request, env: Env, requestId: string): Promise<Response> {
  if (request.method !== "POST") return json(405, { error: { code: "method_not_allowed", message: "Use POST to open subscription management.", requestId } });
  if (!trustedOrigin(request, env)) return json(403, { error: { code: "untrusted_origin", message: "This origin is not allowed to manage billing.", requestId } });
  const accountId = await signedInAccount(request, env);
  if (!accountId) return json(401, { error: { code: "authentication_required", message: "Sign in to manage billing.", requestId } });
  const row = await env.DB?.prepare(
    "SELECT external_customer_id AS customerId, external_subscription_id AS subscriptionId FROM account_entitlements WHERE account_id = ? LIMIT 1",
  ).bind(accountId).first<{ customerId: string | null; subscriptionId: string | null }>();
  if (!row?.customerId || !env.PADDLE_API_KEY) {
    return json(409, { error: { code: "billing_customer_missing", message: "No Paddle billing profile is linked to this account yet.", requestId } });
  }
  const payload = row.subscriptionId ? { subscription_ids: [row.subscriptionId] } : {};
  const response = await paddleRequest(env, "/customers/" + encodeURIComponent(row.customerId) + "/portal-sessions", {
    method: "POST", body: JSON.stringify(payload),
  });
  const data = dataObject(response);
  const urls = data?.urls && typeof data.urls === "object" ? data.urls as Record<string, unknown> : null;
  const general = urls?.general && typeof urls.general === "object" ? urls.general as Record<string, unknown> : null;
  const portal = typeof general?.overview === "string" ? general.overview : "";
  let parsed: URL;
  try { parsed = new URL(portal); }
  catch { return json(502, { error: { code: "billing_portal_failed", message: "Paddle could not create a billing portal link.", requestId } }); }
  if (parsed.origin !== "https://customer-portal.paddle.com") {
    return json(502, { error: { code: "billing_portal_untrusted", message: "Paddle returned an unexpected portal link.", requestId } });
  }
  return json(200, { url: parsed.toString() });
}
async function processSubscriptionEvent(
  env: Env,
  object: Record<string, unknown>,
  occurredAt: string | null,
  eventId: string,
): Promise<void> {
  if (!env.DB) throw new Error("database_unavailable");
  const subscriptionId = typeof object.id === "string" ? object.id : "";
  if (!subscriptionId) { console.warn("paddle_subscription_event_ignored", JSON.stringify({ reason: "missing_subscription_id" })); return; }
  const metadata = customData(object);
  let accountId = typeof metadata.riftpulse_account_id === "string" ? metadata.riftpulse_account_id : "";
  if (!accountId) {
    const prior = await env.DB.prepare(
      "SELECT account_id AS accountId FROM account_entitlements WHERE external_subscription_id = ? LIMIT 1",
    ).bind(subscriptionId).first<{ accountId: string }>();
    accountId = prior?.accountId ?? "";
  }
  if (!accountId) { console.warn("paddle_subscription_event_ignored", JSON.stringify({ reason: "missing_account_custom_data", hasSubscriptionId: true })); return; }
  const prices = itemPriceIds(object);
  const acceptedPremiumPriceIds = [env.PADDLE_PREMIUM_PRICE_ID, env.PADDLE_PREMIUM_YEARLY_PRICE_ID].filter((value): value is string => !!value);
  if (!acceptedPremiumPriceIds.some(priceId => prices.includes(priceId))) { console.warn("paddle_subscription_event_ignored", JSON.stringify({ reason: "premium_price_not_in_subscription_items", itemCount: prices.length, monthlyPriceConfigured: !!env.PADDLE_PREMIUM_PRICE_ID, yearlyPriceConfigured: !!env.PADDLE_PREMIUM_YEARLY_PRICE_ID })); return; }
  const paddleStatus = typeof object.status === "string" ? object.status : "";
  const isActive = paddleStatus === "active" || paddleStatus === "trialing";
  const status = isActive ? "active" : paddleStatus === "canceled" ? "canceled"
    : paddleStatus === "past_due" ? "past_due" : paddleStatus === "paused" ? "revoked" : "revoked";
  const tier = isActive ? "premium" : "free";
  const customerId = typeof object.customer_id === "string" ? object.customer_id : null;
  const timestamp = occurredAt && Number.isFinite(Date.parse(occurredAt))
    ? new Date(occurredAt).toISOString() : new Date().toISOString();

  // D1 executes this batch atomically. The entitlement write checks the last
  // provider event before changing account access, and the state write advances
  // that watermark only when the incoming event is newer.
  const entitlement = env.DB.prepare(
    "INSERT INTO account_entitlements (account_id, tier, status, source, external_subscription_id, external_customer_id, updated_at) VALUES (?, ?, ?, 'paddle', ?, ?, ?) ON CONFLICT(account_id) DO UPDATE SET tier = excluded.tier, status = excluded.status, source = 'paddle', external_subscription_id = excluded.external_subscription_id, external_customer_id = COALESCE(excluded.external_customer_id, account_entitlements.external_customer_id), updated_at = excluded.updated_at WHERE NOT EXISTS (SELECT 1 FROM paddle_subscription_state WHERE account_id = ? AND (occurred_at > ? OR (occurred_at = ? AND event_id >= ?)))",
  ).bind(accountId, tier, status, subscriptionId, customerId, timestamp, accountId, timestamp, timestamp, eventId);
  const state = env.DB.prepare(
    "INSERT INTO paddle_subscription_state (account_id, subscription_id, occurred_at, event_id) VALUES (?, ?, ?, ?) ON CONFLICT(account_id) DO UPDATE SET subscription_id = excluded.subscription_id, occurred_at = excluded.occurred_at, event_id = excluded.event_id WHERE excluded.occurred_at > paddle_subscription_state.occurred_at OR (excluded.occurred_at = paddle_subscription_state.occurred_at AND excluded.event_id > paddle_subscription_state.event_id)",
  ).bind(accountId, subscriptionId, timestamp, eventId);
  const results = await env.DB.batch([entitlement, state]);
  if (results.some(result => !result.success)) throw new Error("entitlement_write_failed");
}
async function processPassPurchase(env: Env, object: Record<string, unknown>): Promise<void> {
  if (!env.DB || !env.PADDLE_TTS_24H_PRICE_ID) throw new Error("pass_not_configured");
  const metadata = customData(object);
  const accountId = typeof metadata.riftpulse_account_id === "string" ? metadata.riftpulse_account_id : "";
  const offer = typeof metadata.riftpulse_offer_key === "string" ? metadata.riftpulse_offer_key : "";
  const transactionId = typeof object.id === "string" ? object.id : "";
  if (!accountId || offer !== TTS_PASS_OFFER || !transactionId || !itemPriceIds(object).includes(env.PADDLE_TTS_24H_PRICE_ID)) {
    console.warn("paddle_tts_pass_event_ignored", JSON.stringify({ hasAccountCustomData: !!accountId, offerMatches: offer === TTS_PASS_OFFER, hasTransactionId: !!transactionId, priceConfigured: !!env.PADDLE_TTS_24H_PRICE_ID, priceMatches: !!env.PADDLE_TTS_24H_PRICE_ID && itemPriceIds(object).includes(env.PADDLE_TTS_24H_PRICE_ID) }));
    return;
  }
  const now = new Date();
  const current = await env.DB.prepare(
    "SELECT MAX(expires_at) AS expiresAt FROM account_passes WHERE account_id = ? AND pass_key = ? AND status = 'active' AND expires_at > ?",
  ).bind(accountId, TTS_PASS_OFFER, now.toISOString()).first<{ expiresAt: string | null }>();
  const starts = current?.expiresAt && Date.parse(current.expiresAt) > now.getTime()
    ? new Date(current.expiresAt) : now;
  const expires = new Date(starts.getTime() + 24 * 60 * 60 * 1000);
  const inserted = await env.DB.prepare(
    "INSERT OR IGNORE INTO account_passes (id, account_id, pass_key, source, status, external_transaction_id, starts_at, expires_at, created_at) VALUES (?, ?, ?, 'paddle', 'active', ?, ?, ?, ?)",
  ).bind(crypto.randomUUID(), accountId, TTS_PASS_OFFER, transactionId, starts.toISOString(), expires.toISOString(), now.toISOString()).run();
  if (!inserted.success) throw new Error("pass_write_failed");
}
async function handleWebhook(request: Request, env: Env, requestId: string): Promise<Response> {
  if (request.method !== "POST") return json(405, { error: { code: "method_not_allowed", message: "Paddle webhooks must use POST.", requestId } });
  if (!env.PADDLE_WEBHOOK_SECRET || !env.DB) {
    return json(503, { error: { code: "webhook_not_configured", message: "Paddle webhook storage is not configured.", requestId } });
  }
  const payload = await request.text();
  const signatureHeader = request.headers.get("paddle-signature") ?? "";
  const payloadBytes = new TextEncoder().encode(payload).byteLength;
  console.info("paddle_webhook_received", JSON.stringify({ method: request.method, hasSignatureHeader: !!signatureHeader, payloadBytes, environment: env.PADDLE_ENV === "live" ? "live" : "sandbox" }));
  if (payloadBytes > 256 * 1024) {
    return json(413, { error: { code: "webhook_too_large", message: "Webhook payload exceeds the size limit.", requestId } });
  }
  const signatureValid = await verifyPaddleSignature(payload, signatureHeader, env.PADDLE_WEBHOOK_SECRET);
  if (!signatureValid) {
    const timestampText = signatureHeader.split(";").map(value => value.trim()).find(value => value.startsWith("ts="))?.slice(3);
    const timestamp = Number(timestampText);
    const timestampSkewSeconds = Number.isFinite(timestamp) ? Math.round(Math.abs(Date.now() / 1000 - timestamp) * 100) / 100 : null;
    console.warn("paddle_webhook_signature_rejected", JSON.stringify({ hasSignatureHeader: !!signatureHeader, timestampSkewSeconds, reason: !signatureHeader ? "missing_signature_header" : timestampSkewSeconds !== null && timestampSkewSeconds > 5 ? "timestamp_outside_five_second_tolerance" : "signature_mismatch" }));
    return json(400, { error: { code: "invalid_webhook_signature", message: "Paddle webhook signature verification failed.", requestId } });
  }
  let event: Record<string, unknown>;
  try { event = JSON.parse(payload) as Record<string, unknown>; }
  catch { return json(400, { error: { code: "invalid_webhook_payload", message: "Webhook body was not valid JSON.", requestId } }); }
  const eventId = typeof event.event_id === "string" ? event.event_id : "";
  const eventType = typeof event.event_type === "string" ? event.event_type : "";
  const occurredAt = typeof event.occurred_at === "string" ? event.occurred_at : null;
  const object = event.data && typeof event.data === "object" && !Array.isArray(event.data)
    ? event.data as Record<string, unknown> : {};
  if (!eventId || !eventType) return json(400, { error: { code: "invalid_webhook_payload", message: "Paddle event ID and type are required.", requestId } });
  console.info("paddle_webhook_signature_verified", JSON.stringify({ eventType, hasEventId: !!eventId, occurredAtPresent: !!occurredAt }));
  const prior = await env.DB.prepare("SELECT event_id FROM paddle_webhook_events WHERE event_id = ? LIMIT 1")
    .bind(eventId).first<{ event_id: string }>();
  if (prior) return json(200, { received: true, duplicate: true });
  try {
    if (eventType.startsWith("subscription.")) {
      await processSubscriptionEvent(env, object, occurredAt, eventId);
    } else if (eventType === "transaction.completed") {
      await processPassPurchase(env, object);
    }
    const saved = await env.DB.prepare(
      "INSERT OR IGNORE INTO paddle_webhook_events (event_id, event_type, occurred_at, processed_at) VALUES (?, ?, ?, ?)",
    ).bind(eventId, eventType, occurredAt, new Date().toISOString()).run();
    if (!saved.success) throw new Error("webhook_event_write_failed");
    return json(200, { received: true });
  } catch (cause) {
    console.error("paddle_webhook_processing_failed", JSON.stringify({ eventType, reason: cause instanceof Error ? cause.message : "unknown_error" }));
    return json(500, { error: { code: "webhook_processing_failed", message: "Paddle event could not be processed. Paddle may retry this notification.", requestId } });
  }
}
export async function handleBillingRequest(request: Request, env: Env, requestId: string): Promise<Response | null> {
  const path = new URL(request.url).pathname;
  if (path === "/api/v1/billing/stripe/webhook") return json(410, { error: { code: "billing_provider_changed", message: "The old billing provider is no longer connected.", requestId } });
  if (path === "/api/v1/billing/paddle/webhook") return handleWebhook(request, env, requestId);
  if (path === "/api/v1/billing/catalog") return billingCatalog(request, env, requestId);
  if (path === "/api/v1/billing/checkout") return createCheckout(request, env, requestId);
  if (path === "/api/v1/billing/portal") return createPortal(request, env, requestId);
  return null;
}
