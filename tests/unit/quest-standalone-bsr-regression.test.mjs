import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { resolve, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const variants = ["quest", "quest-1.45.3"];

for (const variant of variants) {
  const [main, bsr] = await Promise.all([
    readFile(resolve(root, "mods/" + variant + "/src/main.cpp"), "utf8"),
    readFile(resolve(root, "mods/" + variant + "/src/bsr_panel.inc"), "utf8"),
  ]);

  test(variant + " chat pose migrates the backwards 0.7.7 orientation", () => {
    if (variant === "quest-1.45.3") {
      assert.ok(main.includes("rotationEuler = UnityEngine::Vector3(0.0f, 180.0f, 0.0f)"));
      assert.ok(main.includes("rotationEuler.x - 325.0f"));
    } else {
      assert.ok(main.includes("rotationEuler = UnityEngine::Vector3(0.0f, 0.0f, 0.0f)"));
      assert.ok(main.includes("coordinateFrame == 6 && !worldChatSettings.hasRotationOffset"));
      assert.ok(main.includes("rotationEuler.y - 180.0f"));
    }
    assert.ok(main.includes("hasRotationOffset = false"));
  });

  test(variant + " BSR playlist inserts newest requests first and remains session-only", () => {
    assert.match(bsr, /return left\.createdAt > right\.createdAt/);
    assert.match(bsr, /worldBsrPlaylistRequests/);
    assert.match(bsr, /only in memory for the current Beat Saber session/);
    assert.match(bsr, /repository->RemoveLevelPack\(pack\)/);
    assert.match(bsr, /"riftpulse_requests", "RiftPulse Requests", GetRiftPulsePlaylistCover\(\)/);
  });

  test(variant + " BSR uses BeatSaver metadata for the selected map cover", () => {
    assert.match(bsr, /static void StartBsrArtworkRequest\(const std::string& mapKey\)/);
    const start = bsr.indexOf("static void StartBsrArtworkRequest(const std::string& mapKey) {");
    const end = bsr.indexOf("\n}", start);
    const body = bsr.slice(start, end);
    assert.match(body, /metadata->coverUrl/);
    assert.match(body, /QueueBsrMapMetadata\(mapKey\)/);
    assert.match(bsr, /StartBsrArtworkRequest\(selected\.key\)/);
    const rowArtwork = bsr.slice(bsr.indexOf("static void StartBsrRowArtworkRequest("), bsr.indexOf("static void PollBsrRowArtworkRequests("));
    assert.match(rowArtwork, /QueueBsrMapMetadata/);
    assert.match(bsr, /coverURL/);
  });

  test(variant + " Quest artwork memory stays bounded", () => {
    assert.match(bsr, /worldBsrPendingRowArtwork\.size\(\) >= 2/);
    assert.match(bsr, /worldBsrCachedRowArtwork\.size\(\) >= 8/);
    assert.match(bsr, /get_width\(\) <= 1024 && texture->get_height\(\) <= 1024/);
  });

  test(variant + " playlist embeds the RiftPulse logo asset", () => {
    assert.match(main, /riftpulse-playlist-cover-data\.inc\.hpp/);
    if (variant === "quest-1.45.3") {
      assert.match(bsr, /ImageConversion::LoadImage\(texture, imageData\)/);
      assert.match(main, /#include "beatsaber-hook\/shared\/api\.hpp"/);
      assert.match(main, /i2c::functions::initialize\(\)/);
      assert.match(main + bsr, /i2c::functions::gchandle_new/);
    } else {
      assert.match(bsr, /ImageConversion::LoadImage\(texture, imageData, true\)/);
      assert.match(main + bsr, /il2cpp_functions::gchandle_new/);
    }
    assert.match(bsr, /Sprite::Create\(/);
  });

  test(variant + " all in-mod button callbacks use the rooted factory", () => {
    assert.equal((main + bsr).match(/BSML::Lite::CreateUIButton\(/g)?.length ?? 0, 1);
    assert.match(main, /gchandle_new\([\s\S]*clickAction/);
    if (variant === "quest-1.45.3") {
      assert.match(main, /std::vector<Il2CppGCHandle> questButtonActionRoots/);
      assert.match(main, /questButtonActionRoots\.push_back\(actionHandle\)/);
      assert.doesNotMatch(main, /gchandle_new_weakref|gchandle_get_target|PruneQuestButtonActionRoots/);
      assert.match(main, /questSettingsPageRoot = ResolveQuestSettingsSubmenuRoot\(container\)/);
      const startup = main.slice(main.indexOf("static void TryScheduleQuestPanelStartup() {"), main.indexOf("void RiftPulse::ChatPanelDriver::Update()"));
      assert.doesNotMatch(startup, /questPanelStartupCompleted \|\|/);
      assert.match(startup, /moduleInstalledBsr && bsrEnabled && !worldBsrPanelRequested/);
    } else {
      assert.match(main, /questButtonActionRoots\.push_back\(actionHandle\)/);
      const refreshStart = main.indexOf("static void RefreshModuleButtons() {");
      const refreshEnd = main.indexOf("\nstatic ", refreshStart + 1);
      const refresh = main.slice(refreshStart, refreshEnd);
      assert.doesNotMatch(refresh, /SetButtonText\((chatButton|bsrButton|audioButton)/);
      const startup = main.slice(main.indexOf("static void TryScheduleQuestPanelStartup() {"), main.indexOf("void RiftPulse::ChatPanelDriver::Update()"));
      assert.doesNotMatch(startup, /questPanelStartupCompleted \|\|/);
      assert.match(startup, /moduleInstalledBsr && bsrEnabled && !worldBsrPanelRequested/);
    }
  });

  test(variant + " module settings failures fall back to safe defaults and retry", () => {
    assert.match(main, /static float moduleSettingsRetryAt = 0\.0f/);
    const retry = main.slice(main.indexOf("static void ScheduleModuleSettingsRetry() {"), main.indexOf("static void LoadModuleSettings() {"));
    assert.match(retry, /questModuleSettingsLoaded = true/);
    assert.match(retry, /moduleSettingsRetryAt = UnityEngine::Time::get_realtimeSinceStartup\(\) \+ 30\.0f/);
    const load = main.slice(main.indexOf("static void LoadModuleSettings() {"), main.indexOf("static void RefreshSongRequestQueue() {", main.indexOf("static void LoadModuleSettings() {")));
    assert.match(load, /ScheduleModuleSettingsRetry\(\)/);
    assert.match(load, /moduleSettingsRetryAt = 0\.0f/);
    assert.match(bsr, /settingsNow >= moduleSettingsRetryAt/);
    assert.match(bsr, /LoadModuleSettings\(\)/);
  });

}
