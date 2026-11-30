import type { Env } from "./env.ts";
import { createAuth } from "./auth.ts";

const HEADERS = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" };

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
  const auth = createAuth(env);
  if (!auth) return null;
  const session = await auth.api.getSession({ headers: request.headers });
  return session?.user?.id ?? null;
}
function appBase(env: Env): string {
  return (env.APP_BASE_URL ?? "https://app.riftpulse.me").replace(/\/+$/, "");
}
function hex(bytes: Uint8Array): string {
  return Array.from(bytes, byte => byte.toString(16).padStart(2, "0")).join("");
}
export async function verifyStripeSignature(payload: string, header: string, secret: string): Promise<boolean> {
  const fields = header.split(",").map(value => value.trim());
  const timestampText = fields.find(value => value.startsWith("t="))?.slice(2);
  const timestamp = Number(timestampText);
  const signatures = fields.filter(value => value.startsWith("v1=")).map(value => value.slice(3));
  if (!Number.isInteger(timestamp) || signatures.length === 0 || Math.abs(Date.now() / 1000 - timestamp) > 300) return false;
  const key = await crypto.subtle.importKey(
    "raw", new TextEncoder().encode(secret), { name: "HMAC", hash: "SHA-256" }, false, ["sign"],
  );
  const signed = new TextEncoder().encode(timestampText + "." + payload);
  const expected = hex(new Uint8Array(await crypto.subtle.sign("HMAC", key, signed)));
  return signatures.some(signature => {
    if (signature.length !== expected.length) return false;
    let difference = 0;
    for (let i = 0; i < expected.length; i++) difference |= signature.charCodeAt(i) ^ expected.charCodeAt(i);
    return difference === 0;
  });
}
async function stripePost(env: Env, endpoint: string, values: URLSearchParams): Promise<Record<string, unknown> | null> {
  if (!env.STRIPE_SECRET_KEY) return null;
  const response = await fetch("https://api.stripe.com/v1/" + endpoint, {
    method: "POST",
    headers: { authorization: "Basic " + btoa(env.STRIPE_SECRET_KEY + ":"), "content-type": "application/x-www-form-urlencoded" },
    body: values,
  });
  const result = await response.json().catch(() => null) as Record<string, unknown> | null;
  return response.ok && result && typeof result.id === "string" ? result : null;
}
async function createCheckout(request: Request, env: Env, requestId: string): Promise<Response> {
  if (request.method !== "POST") return json(405, { error: { code: "method_not_allowed", message: "Use POST to start Premium checkout.", requestId } });
  if (!trustedOrigin(request, env)) return json(403, { error: { code: "untrusted_origin", message: "This origin is not allowed to start checkout.", requestId } });
  const accountId = await signedInAccount(request, env);
  if (!accountId) return json(401, { error: { code: "authentication_required", message: "Sign in before upgrading.", requestId } });
  if (!env.STRIPE_SECRET_KEY || !env.STRIPE_PREMIUM_PRICE_ID || !env.STRIPE_WEBHOOK_SECRET)
    return json(503, { error: { code: "billing_not_configured", message: "Premium billing needs the Stripe secret key, recurring Price ID, and webhook signing secret.", requestId } });
  const entitlement = await env.DB?.prepare(
    "SELECT tier, status, external_customer_id AS customerId FROM account_entitlements WHERE account_id = ? LIMIT 1",
  ).bind(accountId).first<{ tier: string; status: string; customerId: string | null }>();
  if (entitlement?.tier === "premium" && entitlement.status === "active")
    return json(409, { error: { code: "premium_already_active", message: "Premium is already active on this account.", requestId } });

  const base = appBase(env);
  const form = new URLSearchParams();
  form.set("mode", "subscription");
  form.set("success_url", base + "/?premium=success");
  form.set("cancel_url", base + "/?premium=cancelled");
  form.set("client_reference_id", accountId);
  form.set("line_items[0][price]", env.STRIPE_PREMIUM_PRICE_ID);
  form.set("line_items[0][quantity]", "1");
  form.set("metadata[accountId]", accountId);
  form.set("subscription_data[metadata][accountId]", accountId);
  if (entitlement?.customerId) form.set("customer", entitlement.customerId);

  const session = await stripePost(env, "checkout/sessions", form);
  let checkoutUrl: URL;
  try { checkoutUrl = new URL(typeof session?.url === "string" ? session.url : ""); }
  catch { return json(502, { error: { code: "checkout_session_failed", message: "Stripe did not return a valid Checkout URL.", requestId } }); }
  if (checkoutUrl.origin !== "https://checkout.stripe.com")
    return json(502, { error: { code: "checkout_session_failed", message: "Stripe returned an unexpected Checkout host.", requestId } });
  return json(200, { url: checkoutUrl.toString() });
}
async function createPortal(request: Request, env: Env, requestId: string): Promise<Response> {
  if (request.method !== "POST") return json(405, { error: { code: "method_not_allowed", message: "Use POST to open billing management.", requestId } });
  if (!trustedOrigin(request, env)) return json(403, { error: { code: "untrusted_origin", message: "This origin is not allowed to open billing management.", requestId } });
  const accountId = await signedInAccount(request, env);
  if (!accountId) return json(401, { error: { code: "authentication_required", message: "Sign in before managing Premium.", requestId } });
  if (!env.STRIPE_SECRET_KEY) return json(503, { error: { code: "billing_not_configured", message: "Stripe billing is not configured yet.", requestId } });
  const customer = await env.DB?.prepare(
    "SELECT external_customer_id AS customerId FROM account_entitlements WHERE account_id = ? LIMIT 1",
  ).bind(accountId).first<{ customerId: string | null }>();
  if (!customer?.customerId)
    return json(409, { error: { code: "billing_customer_missing", message: "No Stripe billing profile is attached to this account yet.", requestId } });
  const form = new URLSearchParams();
  form.set("customer", customer.customerId);
  form.set("return_url", appBase(env) + "/?premium=manage");
  const session = await stripePost(env, "billing_portal/sessions", form);
  let portalUrl: URL;
  try { portalUrl = new URL(typeof session?.url === "string" ? session.url : ""); }
  catch { return json(502, { error: { code: "billing_portal_failed", message: "Stripe did not return a valid billing URL.", requestId } }); }
  if (portalUrl.origin !== "https://billing.stripe.com")
    return json(502, { error: { code: "billing_portal_failed", message: "Stripe returned an unexpected billing host.", requestId } });
  return json(200, { url: portalUrl.toString() });
}
async function handleWebhook(request: Request, env: Env, requestId: string): Promise<Response> {
  if (request.method !== "POST") return json(405, { error: { code: "method_not_allowed", message: "Stripe webhooks must use POST.", requestId } });
  if (!env.STRIPE_WEBHOOK_SECRET) return json(503, { error: { code: "webhook_not_configured", message: "The Stripe webhook signing secret is not configured.", requestId } });
  if (!env.DB) return json(503, { error: { code: "database_unavailable", message: "Billing storage is unavailable.", requestId } });
  const payload = await request.text();
  if (!await verifyStripeSignature(payload, request.headers.get("stripe-signature") ?? "", env.STRIPE_WEBHOOK_SECRET))
    return json(400, { error: { code: "invalid_webhook_signature", message: "Stripe webhook signature verification failed.", requestId } });
  let event: Record<string, unknown>;
  try { event = JSON.parse(payload) as Record<string, unknown>; }
  catch { return json(400, { error: { code: "invalid_webhook_payload", message: "Webhook body was not valid JSON.", requestId } }); }

  const type = typeof event.type === "string" ? event.type : "";
  const data = event.data && typeof event.data === "object" ? event.data as Record<string, unknown> : {};
  const object = data.object && typeof data.object === "object" ? data.object as Record<string, unknown> : {};
  const now = new Date().toISOString();

  if (type === "customer.subscription.created" || type === "customer.subscription.updated" || type === "customer.subscription.deleted") {
    const subscriptionId = typeof object.id === "string" ? object.id : "";
    const metadata = object.metadata && typeof object.metadata === "object" ? object.metadata as Record<string, unknown> : {};
    let accountId = typeof metadata.accountId === "string" ? metadata.accountId : "";
    if (!accountId && subscriptionId) {
      const prior = await env.DB.prepare("SELECT account_id AS accountId FROM account_entitlements WHERE external_subscription_id = ? LIMIT 1")
        .bind(subscriptionId).first<{ accountId: string }>();
      accountId = prior?.accountId ?? "";
    }
    if (!accountId || !subscriptionId) return json(200, { received: true, ignored: true });

    const stripeStatus = type === "customer.subscription.deleted" ? "canceled"
      : typeof object.status === "string" ? object.status : "incomplete";
    const itemContainer = object.items && typeof object.items === "object" ? object.items as Record<string, unknown> : {};
    const itemData = Array.isArray(itemContainer.data) ? itemContainer.data as Array<Record<string, unknown>> : [];
    const containsPremiumPrice = !!env.STRIPE_PREMIUM_PRICE_ID && itemData.some(item => {
      const price = item.price;
      const priceId = typeof price === "string" ? price
        : price && typeof price === "object" && typeof (price as Record<string, unknown>).id === "string"
          ? (price as Record<string, unknown>).id : "";
      return priceId === env.STRIPE_PREMIUM_PRICE_ID;
    });
    const active = (stripeStatus === "active" || stripeStatus === "trialing") && containsPremiumPrice;
    const status = active ? "active" : stripeStatus === "canceled" ? "canceled"
      : stripeStatus === "past_due" || stripeStatus === "unpaid" || stripeStatus === "incomplete" ? "past_due" : "revoked";
    const tier = active ? "premium" : "free";
    const customerId = typeof object.customer === "string" ? object.customer
      : object.customer && typeof object.customer === "object" && typeof (object.customer as Record<string, unknown>).id === "string"
        ? (object.customer as Record<string, unknown>).id as string : null;
    await env.DB.prepare(
      "INSERT INTO account_entitlements (account_id, tier, status, source, external_subscription_id, external_customer_id, updated_at) VALUES (?, ?, ?, 'stripe', ?, ?, ?) ON CONFLICT(account_id) DO UPDATE SET tier = excluded.tier, status = excluded.status, source = 'stripe', external_subscription_id = excluded.external_subscription_id, external_customer_id = COALESCE(excluded.external_customer_id, account_entitlements.external_customer_id), updated_at = excluded.updated_at",
    ).bind(accountId, tier, status, subscriptionId, customerId, now).run();
  }
  return json(200, { received: true });
}
export async function handleBillingRequest(request: Request, env: Env, requestId: string): Promise<Response | null> {
  const path = new URL(request.url).pathname;
  if (path === "/api/v1/billing/stripe/webhook") return handleWebhook(request, env, requestId);
  if (path === "/api/v1/billing/checkout") return createCheckout(request, env, requestId);
  if (path === "/api/v1/billing/portal") return createPortal(request, env, requestId);
  return null;
}