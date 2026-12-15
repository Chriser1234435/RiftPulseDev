import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";

const factory = await readFile(new URL("../../mods/pcvr/RiftPulseTextureFactory.cs", import.meta.url), "utf8");

test("PCVR HMUI surface tint is preserved through material normalization", () => {
  const tintStart = factory.indexOf("public static void ApplyTintedColor");
  const materialStart = factory.indexOf("public static void ApplyUiMaterial(");
  const materialEnd = factory.indexOf("public static void ApplyUiMaterialToSubtree");
  assert.ok(tintStart >= 0 && materialStart > tintStart && materialEnd > materialStart);

  const tint = factory.slice(tintStart, materialStart);
  const materialOnly = factory.slice(materialStart, materialEnd);

  assert.ok(tint.includes("image.color = color"));
  assert.ok(tint.includes("imageView.gradient = false"));
  assert.ok(tint.includes("imageView.color0 = color"));
  assert.ok(tint.includes("imageView.color1 = color"));
  assert.ok(!tint.includes("imageView.color0 = Color.white"));
  assert.ok(!tint.includes("imageView.color1 = Color.white"));
  assert.ok(!materialOnly.includes("color0 ="));
  assert.ok(!materialOnly.includes("color1 ="));
});

test("PCVR panel background pass applies its tint after assigning the shared material", () => {
  const start = factory.indexOf("public static void ApplyPanelBackgrounds");
  const end = factory.indexOf("public static void ApplySolidColor", start);
  assert.ok(start >= 0 && end > start);
  const backgrounds = factory.slice(start, end);
  assert.ok(backgrounds.includes("ApplyUiMaterialToSubtree(panel)"));
  assert.ok(backgrounds.includes("ApplyTintedColor(image, color, false)"));
});