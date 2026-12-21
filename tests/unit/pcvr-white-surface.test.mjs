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

test("PCVR custom Unity Images resolve Beat Saber built-in UINoGlow material", () => {
  assert.ok(factory.includes("Resources.FindObjectsOfTypeAll<Material>()"));
  assert.ok(factory.includes('candidate.name, "UINoGlow"'));
  assert.ok(factory.includes("image.material = material"));
  assert.ok(!factory.includes('Shader.Find("UI/Default")'));
  assert.ok(!factory.includes("new Material(shader)"));
});

test("PCVR settings share dark scrollable panels across Chat, BSR, Audio, and dashboard pages", async () => {
  for (const name of bsmlFiles) {
    const source = await readFile(new URL(name, root), "utf8");
    assert.ok(
      source.startsWith('<bg background="round-rect-panel" background-color="#07111DE8">'),
      name + " is missing its explicit dark BSML root background",
    );
    if (name === "chatsettings.bsml" || name === "bsrsettings.bsml") {
      assert.ok(source.includes("<scrollable-settings-container"), name + " must retain the native scroll container");
      assert.ok(source.includes('bg="round-rect-panel" bg-color="#07111DE8"'),
        name + " must use the same dark rounded inner settings surface as TTS");
    }
  }
});

test("PCVR dashboard removes the generated image backdrop and preserves native HMUI surfaces", () => {
  assert.ok(!flow.includes("TintDarkPanel("));
  assert.ok(!flow.includes("ApplyPanelBackgrounds("));
  assert.ok(!flow.includes("ApplyUiMaterialToSubtree(_riftPulseRoot)"));
  assert.ok(!flow.includes("ApplyMainMenuBackdrop"), "The generated image backdrop must be removed entirely.");
});
