import { useEffect, useRef, useState } from "react";
import {
  ArrowRight, BadgeCheck, Check, Clock3, CreditCard, Gift, LockKeyhole,
  RefreshCw, ShieldCheck, Sparkles, X,
} from "lucide-react";

type PaddlePrice = {
  id: string;
  amount: string;
  currencyCode: string;
  interval: string | null;
  formatted: string;
};
type Pass = { id: string; passKey: string; startsAt: string; expiresAt: string };
type Catalog = {
  provider: "paddle";
  environment: "sandbox" | "live";
  clientToken: string | null;
  billingReady: boolean;
  prices: { premium: PaddlePrice | null; ttsPass: PaddlePrice | null };
  tier: "free" | "premium";
  subscriptionStatus: string;
  billingPortalReady: boolean;
  hasSubscription: boolean;
  hasTtsPass: boolean;
  passes: Pass[];
};
declare global {
  interface Window {
    Paddle?: {
      Environment: { set(environment: "sandbox" | "production"): void };
      Initialize(options: {
        token: string;
        successUrl?: string;
        eventCallback?: (event: { name: string }) => void;
      }): void;
    };
  }
}

const comparison = [
  { feature: "Chat + BSR Song Request", free: "Included", premium: "Included", kind: "both" },
  { feature: "One RiftPulse account across PCVR + Quest", free: true, premium: true, kind: "both" },
  { feature: "Shared TTS settings and voice selection", free: true, premium: true, kind: "both" },
  { feature: "Twitch / YouTube / TikTok-specific audio profiles", free: false, premium: true, kind: "premium" },
  { feature: "Custom event sound assignments", free: "3 mappings", premium: "All 11 events", kind: "premium" },
  { feature: "TTS message length limit", free: "120 characters", premium: "Up to 240 characters", kind: "premium" },
  { feature: "TTS speech-rate and pitch range", free: "Basic range", premium: "Expanded range", kind: "premium" },
  { feature: "TTS cooldown", free: "2.5 seconds minimum", premium: "0.5 seconds minimum", kind: "premium" },
  { feature: "Blocked-word list", free: "10 words", premium: "100 words", kind: "premium" },
  { feature: "Custom sound library", free: "5 files · 20 MB", premium: "25 files · 250 MB", kind: "premium" },
  { feature: "Maximum sound upload", free: "3 MB · 8 seconds", premium: "10 MB · 15 seconds", kind: "premium" },
  { feature: "Monthly sound uploads", free: "20", premium: "100", kind: "premium" },
  { feature: "Monthly custom sound operations", free: "100 uploads / 8,000 downloads", premium: "4,000 uploads / 40,000 downloads", kind: "premium" },
  { feature: "Time-limited TTS pass", free: "Available separately", premium: "Not needed", kind: "pass" },
] as const;

function fmtDate(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString(undefined, {
    month: "short", day: "numeric", year: "numeric", hour: "numeric", minute: "2-digit",
  });
}

export default function PricingPage({ onPlanChange }: { onPlanChange?: (tier: "free" | "premium") => void }) {
  const [catalog, setCatalog] = useState<Catalog | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState<"premium_monthly" | "tts_24h" | "portal" | null>(null);
  const [discountCode, setDiscountCode] = useState("");
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const initializedToken = useRef("");

  const reload = async () => {
    setLoading(true);
    setError("");
    try {
      const response = await fetch("/api/v1/billing/catalog", {
        credentials: "include", cache: "no-store",
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not load RiftPulse pricing.");
      setCatalog(result as Catalog);
      onPlanChange?.(result.tier === "premium" ? "premium" : "free");
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not load RiftPulse pricing.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void reload(); }, []);

  useEffect(() => {
    const token = catalog?.clientToken;
    if (!token || initializedToken.current === token) return;
    const initialize = () => {
      if (!window.Paddle || initializedToken.current === token) return;
      try {
        if (catalog.environment === "live") window.Paddle.Environment.set("production");
        else window.Paddle.Environment.set("sandbox");
        window.Paddle.Initialize({
          token,
          successUrl: `${window.location.origin}/pricing?payment=complete`,
          eventCallback: event => {
            if (event.name !== "checkout.completed") return;
            setMessage("Payment confirmed by Paddle. Refreshing your RiftPulse access…");
            setBusy(null);
            void reload();
          },
        });
        initializedToken.current = token;
      } catch {
        setError("Paddle Checkout could not initialize. Refresh the page or try again later.");
      }
    };
    const existing = document.getElementById("paddle-js") as HTMLScriptElement | null;
    if (window.Paddle) { initialize(); return; }
    if (existing) {
      existing.addEventListener("load", initialize, { once: true });
      existing.addEventListener("error", () => setError("Paddle Checkout could not load."), { once: true });
      return;
    }
    const script = document.createElement("script");
    script.id = "paddle-js";
    script.src = "https://cdn.paddle.com/paddle/v2/paddle.js";
    script.async = true;
    script.onload = initialize;
    script.onerror = () => setError("Paddle Checkout could not load.");
    document.head.appendChild(script);
  }, [catalog?.clientToken, catalog?.environment]);

  useEffect(() => {
    const query = new URLSearchParams(window.location.search);
    if (query.get("payment") === "complete") {
      setMessage("Payment submitted. Your account access will update when Paddle confirms the transaction.");
      void reload();
    }
    if (query.get("payment") === "cancelled") setMessage("Checkout was cancelled. Your current plan has not changed.");
  }, []);

  const checkout = async (offer: "premium_monthly" | "tts_24h") => {
    setBusy(offer); setMessage(""); setError("");
    try {
      const response = await fetch("/api/v1/billing/checkout", {
        method: "POST",
        credentials: "include",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({
          offer,
          ...(discountCode.trim() ? { discountCode: discountCode.trim() } : {}),
        }),
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not start checkout.");
      if (typeof result.checkoutUrl !== "string") throw new Error("Paddle did not return a checkout link.");
      window.location.assign(result.checkoutUrl);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not start checkout.");
      setBusy(null);
    }
  };

  const openPortal = async () => {
    setBusy("portal"); setError(""); setMessage("");
    try {
      const response = await fetch("/api/v1/billing/portal", {
        method: "POST", credentials: "include",
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not open billing management.");
      if (typeof result.url !== "string") throw new Error("Paddle did not return a billing portal link.");
      window.location.assign(result.url);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not open billing management.");
      setBusy(null);
    }
  };

  const premiumPrice = catalog?.prices.premium;
  const ttsPrice = catalog?.prices.ttsPass;
  const billingReady = !!catalog?.billingReady;
  const premiumActive = catalog?.tier === "premium";
  const ttsPasses = catalog?.passes.filter(pass => pass.passKey === "tts_24h") ?? [];
  const offerCurrency = premiumPrice?.currencyCode ?? ttsPrice?.currencyCode ?? "USD";

  return (
    <section className="pricing-page">
      <header className="pricing-hero">
        <div className="pricing-overline"><Sparkles size={14} /> RIFTPULSE PLANS</div>
        <h1>Make more of your <span>stream.</span></h1>
        <p>Start free, configure your shared TTS settings right away, and choose Premium or a 24-hour pass only when you need higher limits or expanded audio features. Your access follows your RiftPulse account on every paired device.</p>
        <div className="pricing-trust-points">
          <span><ShieldCheck size={15} /> Account-wide access</span>
          <span><CreditCard size={15} /> Secure hosted checkout</span>
          <span><RefreshCw size={15} /> Syncs to PCVR + Quest</span>
        </div>
      </header>

      {(message || error) && <div className={error ? "pricing-notice is-error" : "pricing-notice"} role="status">
        {error ? <X size={16} /> : <BadgeCheck size={16} />}{error || message}
      </div>}

      <div className="pricing-current-state">
        <div>
          <span className="pricing-state-label">YOUR ACCOUNT</span>
          <b>{premiumActive ? "RiftPulse Premium is active" : "RiftPulse Free"}</b>
          <small>{premiumActive
            ? "Premium is attached to your RiftPulse account and syncs to all paired devices."
            : "Your account can be used on PCVR and compatible Quest builds. Upgrade once; access follows the account."}</small>
          {ttsPasses.map(pass => <small className="pricing-pass-line" key={pass.id}>
            <Clock3 size={13} /> 24-hour TTS access · expires {fmtDate(pass.expiresAt)}
          </small>)}
        </div>
        <div className="pricing-current-actions">
          {premiumActive && <button className="pricing-secondary-button" onClick={() => void openPortal()} disabled={busy !== null}>
            {busy === "portal" ? "Opening…" : "Manage subscription"}
          </button>}
          <button className="pricing-secondary-button" onClick={() => void reload()} disabled={loading}>
            <RefreshCw size={14} /> Refresh access
          </button>
        </div>
      </div>

      <div className="pricing-offers">
        <article className="pricing-offer-card">
          <div className="pricing-offer-top">
            <span className="pricing-plan-label">FREE</span>
            <span className="pricing-plan-status">Always free</span>
          </div>
          <h2>Start with the essentials.</h2>
          <p className="pricing-offer-copy">Everything you need to get your stream connected and your Beat Saber setup running.</p>
          <div className="pricing-price"><b>$0</b><span>forever</span></div>
          <ul className="pricing-benefits">
            <li><Check size={16} /> Chat + BSR Song Request</li>
            <li><Check size={16} /> One account for PCVR and Quest</li>
            <li><Check size={16} /> 3 custom event sound mappings</li>
            <li><Check size={16} /> 5 sounds · 20 MB storage</li>
            <li><Check size={16} /> All shared TTS settings and voice selection</li>
            <li><Check size={16} /> Free TTS limits: 120 characters, basic rate range, 2.5-second cooldown, and 10 blocked words</li>
          </ul>
          <button className="pricing-free-button" disabled>Included with every account</button>
        </article>

        <article className="pricing-offer-card is-premium">
          <div className="pricing-recommended"><Sparkles size={13} /> FULL RIFTPULSE EXPERIENCE</div>
          <div className="pricing-offer-top">
            <span className="pricing-plan-label premium">PREMIUM</span>
            <span className="pricing-plan-status">Monthly subscription</span>
          </div>
          <h2>Your stream, fully customized.</h2>
          <p className="pricing-offer-copy">More control over how every platform sounds, with room to build a soundtrack for your community.</p>
          <div className="pricing-price">
            <b>{loading ? "…" : premiumPrice?.formatted ?? "Price pending"}</b>
            <span>{premiumPrice?.interval ? "per " + premiumPrice.interval : "monthly · billed by Paddle"}</span>
          </div>
          <ul className="pricing-benefits">
            <li><Check size={16} /> Everything in Free</li>
            <li><Check size={16} /> Separate Twitch, YouTube + TikTok profiles</li>
            <li><Check size={16} /> Custom sounds for all 11 supported events</li>
            <li><Check size={16} /> Higher TTS limits: up to 240 characters, expanded rate range, 0.5-second cooldown, and 100 blocked words</li>
            <li><Check size={16} /> 25 sounds · 250 MB storage</li>
            <li><Check size={16} /> 10 MB uploads · up to 15-second sounds</li>
            <li><Check size={16} /> 100 uploads each month</li>
            <li><Check size={16} /> Priority room for future Premium tools</li>
          </ul>
          <button
            className="pricing-primary-button"
            onClick={() => void checkout("premium_monthly")}
            disabled={!billingReady || loading || busy !== null || premiumActive}
          >
            {premiumActive ? "Premium is active" : busy === "premium_monthly" ? "Opening checkout…" : billingReady ? "Get RiftPulse Premium" : "Premium checkout setup pending"}
            <ArrowRight size={16} />
          </button>
          <small className="pricing-fine-print">Secure checkout and subscription management are handled by Paddle. Cancel through the hosted billing portal.</small>
        </article>

        <article className="pricing-offer-card pricing-pass-card">
          <div className="pricing-offer-top">
            <span className="pricing-plan-label pass">24-HOUR PASS</span>
            <span className="pricing-plan-status">One-time purchase</span>
          </div>
          <h2>Need TTS for one stream?</h2>
          <p className="pricing-offer-copy">Temporarily raise your TTS limits for 24 hours without starting a monthly subscription. All shared TTS settings are already available on Free.</p>
          <div className="pricing-price"><b>{loading ? "…" : ttsPrice?.formatted ?? "Price pending"}</b><span>one-time · {offerCurrency}</span></div>
          <ul className="pricing-benefits">
            <li><Check size={16} /> Expanded TTS length, rate, pitch, cooldown, and blocked-word limits</li>
            <li><Check size={16} /> All shared TTS settings stay available on every plan</li>
            <li><Check size={16} /> Starts as soon as payment is confirmed</li>
            <li><Check size={16} /> No recurring subscription</li>
            <li><X size={16} className="not-included" /> Does not unlock Premium sound storage or platform-specific profiles</li>
          </ul>
          <button
            className="pricing-pass-button"
            onClick={() => void checkout("tts_24h")}
            disabled={!billingReady || loading || busy !== null || premiumActive}
          >
            {premiumActive ? "Included with Premium" : busy === "tts_24h" ? "Opening checkout…" : catalog?.hasTtsPass ? "Extend TTS access by 24 hours" : "Get a 24-hour TTS pass"}
            <Clock3 size={16} />
          </button>
          <small className="pricing-fine-print">The pass is tied to your RiftPulse account, not a single game installation.</small>
        </article>
      </div>

      <section className="pricing-comparison">
        <div className="pricing-section-heading">
          <span className="pricing-overline">SIDE BY SIDE</span>
          <h2>See what you unlock.</h2>
          <p>All plan limits are enforced by RiftPulse on the server, not just hidden in the website controls.</p>
        </div>
        <div className="pricing-table-wrap">
          <table className="pricing-table">
            <thead><tr><th>Feature</th><th>Free</th><th>Premium</th></tr></thead>
            <tbody>
              {comparison.map(row => <tr key={row.feature}>
                <th scope="row">{row.feature}</th>
                <td data-label="Free">{typeof row.free === "boolean" ? row.free ? <Check className="included" size={17} /> : <X className="excluded" size={16} /> : row.free}</td>
                <td data-label="Premium">{typeof row.premium === "boolean" ? row.premium ? <Check className="included" size={17} /> : <X className="excluded" size={16} /> : row.premium}</td>
              </tr>)}
            </tbody>
          </table>
        </div>
      </section>

      <section className="pricing-promo">
        <div>
          <span className="pricing-overline"><Gift size={14} /> BETA TESTER THANK-YOU</span>
          <h2>Have a tester code?</h2>
          <p>Enter the code supplied by the RiftPulse team during checkout. Tester offers can grant one month of Premium without charging for that first billing period.</p>
        </div>
        <label>
          <span>Promo code</span>
          <input value={discountCode} onChange={event => setDiscountCode(event.target.value.replace(/[^A-Za-z0-9]/g, "").slice(0, 32))} maxLength={32} placeholder="Enter your code" autoComplete="off" />
          <small>Codes are checked by Paddle and may be limited by product, expiry, and number of redemptions.</small>
        </label>
      </section>

      <div className="pricing-footnote">
        <ShieldCheck size={16} />
        <p>Purchases and access are tied to your signed-in RiftPulse account. After payment is confirmed by Paddle, the same Premium status or active pass is returned to every PCVR and Quest device paired to that account. You do not need to buy Premium separately for each version.</p>
      </div>

      {!billingReady && !loading && <div className="pricing-setup-note">
        <LockKeyhole size={15} /> Pricing is displayed when the Paddle catalog is connected. Checkout stays disabled until the payment account, product prices, client token, and signed webhook are configured.
      </div>}
    </section>
  );
}
