import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { resolve } from "node:path";

const root = process.cwd();
const [html, app] = await Promise.all([
  readFile(resolve(root, "index.html"), "utf8"),
  readFile(resolve(root, "apps/web/src/App.tsx"), "utf8"),
]);

test("website declares UTF-8 and dashboard UI contains no mojibake strings", () => {
  assert.match(html, /<meta charset="UTF-8"\s*\/>/i);

  const mojibakeMarkers = [
    "\u00e2\u20ac", "\u00e2\u2013", "\u00e2\u2122",
    "\u00c2\u00b7", "\u00c2\u00a9", "\u00c3\u2014",
    "\u00ce\u201c\u00c3\u2021\u00c2\u00a3", "\u00e2\u201d\u00ac",
  ];
  assert.equal(
    mojibakeMarkers.some((marker) => app.includes(marker)),
    false,
    "App.tsx must not contain common UTF-8/Windows-1252 mojibake markers",
  );

  assert.ok(app.includes('? "\u2014" : String(viewerAggregate.total)'));
  assert.ok(app.includes('“RiftPulse,” “we,” “us,” or “our”'));
  assert.ok(app.includes('“AS IS” and “AS AVAILABLE,”'));
});
