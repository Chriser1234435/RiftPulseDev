import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { resolve, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const [html, app, mobileCss, main, pricingPage, styles, productionConfig] = await Promise.all([
  readFile(resolve(root, "index.html"), "utf8"),
  readFile(resolve(root, "apps/web/src/App.tsx"), "utf8"),
  readFile(resolve(root, "apps/web/src/mobile.css"), "utf8"),
  readFile(resolve(root, "apps/web/src/main.tsx"), "utf8"),
  readFile(resolve(root, "apps/web/src/PricingPage.tsx"), "utf8"),
  readFile(resolve(root, "apps/web/src/styles.css"), "utf8"),
  readFile(resolve(root, "wrangler.production.jsonc"), "utf8"),
]);

test("mobile mode is detected before first paint and labels the root device class", () => {
  assert.match(html, /matchMedia\("\(max-width: 760px\), \(pointer: coarse\)"\)/);
  assert.match(html, /dataset\.device = mobile \? "mobile" : "desktop"/);
  assert.match(app, /const detectMobileDevice = \(\) =>/);
  assert.match(app, /setIsMobileDevice\(mobile\)/);
  assert.match(app, /addEventListener\("orientationchange"/);
  assert.match(app, /addEventListener\("resize"/);
});

test("mobile navigation provides five focused destinations and an account path to billing", () => {
  for (const label of ["Home", "Modules", "Connect", "Devices", "Downloads"]) {
    assert.match(app, new RegExp('mobileLabel: "' + label + '"'));
  }
  assert.match(app, /Plans &amp; billing|Plans & billing/);
  assert.match(mobileCss, /grid-template-columns:repeat\(5,minmax\(0,1fr\)\)/);
});

test("mobile dashboard has dedicated overview, modules, integrations, devices, and downloads screens", () => {
  for (const page of ["overview", "modules", "integrations", "devices", "downloads"]) {
    assert.match(app, new RegExp('data-mobile-page="' + page + '"'));
    assert.match(mobileCss, new RegExp('data-mobile-active="' + page + '"'));
  }
  assert.match(app, /data-mobile-active=\{activeTab\.toLowerCase\(\)\}/);
  assert.match(mobileCss, /\.mobile-page\{display:none!important/);
});

test("dedicated mobile stylesheet loads after desktop styles and uses safe-area-aware fixed navigation", () => {
  assert.ok(main.indexOf('import "./styles.css"') < main.indexOf('import "./mobile.css"'));
  assert.match(mobileCss, /position:fixed!important;inset:auto 0 0!important/);
  assert.match(mobileCss, /env\(safe-area-inset-bottom\)/);
  assert.match(mobileCss, /max-width:430px/);
  assert.match(mobileCss, /orientation:landscape/);
});

test("Premium pricing supports monthly/yearly billing with verified two-month savings", () => {
  assert.match(pricingPage, /setBillingCycle\("monthly"\)/);
  assert.match(pricingPage, /setBillingCycle\("yearly"\)/);
  assert.match(pricingPage, /premium_yearly/);
  assert.match(pricingPage, /yearlyHasTwoMonthsFree/);
  assert.match(pricingPage, /SAVE 2 MONTHS/);
  assert.doesNotMatch(pricingPage, /liveCheckoutDisabled/);
  assert.match(pricingPage, /live_\[A-Za-z0-9\]\{27\}/);
  assert.match(productionConfig, /"PADDLE_ENV":\s*"live"/);
  assert.match(productionConfig, /pri_01m9dpxawdhrcx3nh3cm2h87ww/);
  assert.match(productionConfig, /pri_01m9dq0xkgfw6nstzc4t3rwayg/);
  assert.match(productionConfig, /pri_01m9dpz4w9kg9j0vr3f3g60tcj/);
});

test("pricing comparison table fits mobile width without a forced 560px overflow", () => {
  const mobileFix = styles.lastIndexOf(".pricing-table{width:100%;min-width:0;max-width:100%");
  assert.ok(mobileFix >= 0, "final mobile pricing rule must remove the 560px minimum table width");
  assert.ok(styles.slice(mobileFix).includes("grid-template-columns:repeat(2,minmax(0,1fr))"));
  assert.match(styles.slice(mobileFix), /overflow-wrap:anywhere/);
});
