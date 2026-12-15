import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";

const root = new URL("../../mods/pcvr/", import.meta.url);
const factory = await readFile(new URL("RiftPulseTextureFactory.cs", root), "utf8");
const flow = await readFile(new URL("RiftPulseFlowCoordinator.cs", root), "utf8");
const bsmlFiles = [
  "pairing.bsml",
  "chatsettings.bsml",
  "bsrsettings.bsml",
  "moduleSettings.bsml",
  "audioSettings.bsml",
  "chatmodulesettings.bsml",
];

test("PCVR custom Unity Images resolve Beat Saber's built-in UINoGlow material", () => {
  assert.ok(factory.includes("Resources.FindObjectsOfTypeAll<Material>()"));
  assert.ok(factory.includes('candidate.name, "UINoGlow"'));
  assert.ok(factory.includes("image.material = material"));
  assert.ok(!factory.includes('Shader.Find("UI/Default")'));
  assert.ok(!factory.includes("new Material(shader)"));
});

test("every PCVR BSML root has a dark built-in rounded panel background", async () => {
  for (const name of bsmlFiles) {
    const source = await readFile(new URL(name, root), "utf8");
    assert.ok(
      source.startsWith('<bg background="round-rect-panel" background-color="#07111DE8">'),
      name + " is missing its explicit dark BSML root background",
    );
  }
});
test("PCVR dashboard preserves native HMUI surfaces and never falls back to white", () => {
  assert.ok(!flow.includes("TintDarkPanel("));
  assert.ok(!flow.includes("ApplyPanelBackgrounds("));
  assert.ok(!flow.includes("ApplyUiMaterialToSubtree(_riftPulseRoot)"));

  const start = flow.indexOf("private void ApplyMainMenuBackdrop()");
  const end = flow.indexOf("private static void TintButton", start);
  assert.ok(start >= 0 && end > start);
  const backdrop = flow.slice(start, end);
  assert.ok(backdrop.includes("if (uiMaterial == null)"));
  assert.ok(backdrop.includes("background.enabled = false"));
  assert.ok(backdrop.includes("background.material = uiMaterial"));
});