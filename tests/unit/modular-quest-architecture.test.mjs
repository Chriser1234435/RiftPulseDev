import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";

const root = process.cwd();
const read = (relative) => fs.readFileSync(path.join(root, relative), "utf8");
const json = (relative) => JSON.parse(read(relative).replace(/^\uFEFF/, ""));
const questPackageScript = read("package-quest-modular-0.7.9.ps1");

test("Quest QMOD packaging writes BOM-free manifests and rejects invalid archive metadata", () => {
  assert.match(questPackageScript, /UTF8Encoding\(\$false\)/);
  assert.ok(questPackageScript.includes("WriteAllText($modPath"));
  assert.ok(questPackageScript.includes("WriteAllText($qpmPath"));
  assert.ok(questPackageScript.includes("ConvertTo-Json -Depth 12), $utf8"));
  assert.match(questPackageScript, /QMOD manifest has UTF-8 BOM/);
});
for (const [variant, gameVersion, packageVersion] of [
  ["quest", "1.40.8", "1.40.8_7379"],
  ["quest-1.45.3", "1.45.3", "1.45.3_30054"],
]) {
  const base = path.join("mods", variant);
  const coreSource = read(path.join(base, "src/main.cpp"));
  const menuSource = read(path.join(base, "src/menu-layout-port.inc"));
  const bsrSource = read(path.join(base, "src/bsr_panel.inc"));
  const audioSource = read(path.join(base, "src/audio-runtime.inc"));
  const cmake = read(path.join(base, "CMakeLists.txt"));
  const coreManifest = json(path.join(base, "mod.json"));
  const qpm = json(path.join(base, "qpm.json"));

  test(gameVersion + " Core identity and binary filename match QPM metadata", () => {
    assert.equal(coreManifest.id, "riftpulse");
    assert.equal(coreManifest.version, "0.7.9");
    assert.equal(coreManifest.packageVersion, packageVersion);
    assert.ok(coreManifest.modFiles.includes("libriftpulse.so"));
    assert.equal(qpm.info.id, "riftpulse");
    assert.equal(qpm.info.additionalData.overrideSoName, "libriftpulse.so");
    assert.match(coreSource, /modInfo\{MOD_ID,\s*VERSION,\s*0\}/);
  });

  test(gameVersion + " RiftPulse menu cards render through tinted HMUI ImageView", () => {
    assert.match(coreSource, /BSML::Lite::CreateImage\(parent, sprite, position, size\)/);
    assert.match(coreSource, /image->set_useScriptableObjectColors\(false\)/);
    assert.match(coreSource, /image->set_gradient\(false\)/);
    assert.match(coreSource, /image->set_color0\(color\)/);
    assert.match(coreSource, /image->set_color1\(color\)/);
    if (variant === "quest-1.45.3") {
      assert.match(menuSource, /static void DisableQuestLayoutGroupBackplate/);
      assert.equal((menuSource.match(/DisableQuestLayoutGroupBackplate\(object\)/g) || []).length, 2);
    }
  });
  test(gameVersion + " Settings open full-page submenus, never module popups", () => {
    assert.match(coreSource, /CreateScrollableSettingsContainer\(pageHostRaw->get_transform\(\)\)/);
    assert.match(coreSource, /hostImage->set_raycastTarget\(false\)/);
    assert.match(coreSource, /questSettingsPageRoot = (?:ResolveQuestSettingsSubmenuRoot\(container\)|pageHostRaw)/);
    assert.match(coreSource, /BeginQuestSettingsSubmenu\("modules"/);
    assert.match(coreSource, /BeginQuestSettingsSubmenu\("chat"/);
    assert.match(coreSource, /BeginQuestSettingsSubmenu\("bsr"/);
    assert.match(audioSource, /BeginQuestSettingsSubmenu\("audio"/);
    assert.match(coreSource, /DisableQuestViewControllerBackplate\(viewController\)/);
    assert.doesNotMatch(coreSource, /moduleSettingsModal|worldChatSettingsModal/);
    assert.doesNotMatch(audioSource, /audioSettingsModal|CreateModal/);
  });

  test(gameVersion + " Paired startup opens enabled installed floating panels safely", () => {
    assert.match(coreSource, /questModuleSettingsLoaded = true/);
    assert.match(coreSource, /static void TryScheduleQuestPanelStartup\(\)/);
    assert.match(coreSource, /questPanelStartupCompleted/);
    assert.match(coreSource, /worldChatPanelRequested = true/);
    assert.match(coreSource, /worldBsrPanelRequested = true/);
    assert.match(bsrSource, /TryScheduleQuestPanelStartup\(\);/);
  });
  test(gameVersion + " Core exposes registration and gates optional modules", () => {
    assert.match(coreSource, /visibility\("default"\)[\s\S]*RiftPulseCoreRegisterModule/);
    assert.match(coreSource, /moduleInstalledChat = true/);
    assert.match(coreSource, /moduleInstalledBsr = true/);
    assert.match(coreSource, /moduleInstalledAudio = true/);
    assert.match(menuSource, /if \(moduleInstalledChat\)/);
    assert.match(menuSource, /if \(moduleInstalledBsr\)/);
    assert.match(menuSource, /if \(moduleInstalledAudio\)/);
    assert.match(coreSource, /if \(!moduleInstalledBsr\)/);
    assert.match(coreSource, /if \(!moduleInstalledChat\)/);
    assert.match(coreSource, /moduleInstalledAudio && audioEnabled/);
  });

  test(gameVersion + " CMake builds exactly three optional registration modules", () => {
    assert.match(cmake, /foreach\(RIFTPULSE_MODULE IN ITEMS chat bsr audio\)/);
    assert.match(cmake, /modules\/\$\{RIFTPULSE_MODULE\}_module\.cpp/);
    assert.match(cmake, /OUTPUT_NAME "riftpulse-\$\{RIFTPULSE_MODULE\}"/);
    assert.equal((cmake.match(/foreach\(RIFTPULSE_MODULE IN ITEMS/g) || []).length, 1);
  });

  for (const [module, file, binary] of [
    ["chat", "modules/chat.mod.json", "libriftpulse-chat.so"],
    ["bsr", "modules/bsr.mod.json", "libriftpulse-bsr.so"],
    ["audio", "modules/audio.mod.json", "libriftpulse-audio.so"],
  ]) {
    const manifest = json(path.join(base, file));
    const source = read(path.join(base, "modules", module + "_module.cpp"));

    test(gameVersion + " " + module + " module declares Core dependency and resolves loader exports", () => {
      assert.equal(manifest.id, "riftpulse-" + module);
      assert.equal(manifest.version, "0.7.9");
      assert.equal(manifest.packageVersion, packageVersion);
      assert.ok(manifest.modFiles.includes(binary));
      assert.ok(manifest.dependencies.some((dep) => dep.id === "riftpulse" && dep.version === "^0.7.9" && dep.downloadIfMissing));
      assert.match(source, /CModInfo coreInfo\{"riftpulse", "0\.7\.9", 0\}/);
      assert.match(source, /dlsym\(loader, "modloader_require_mod"\)/);
      assert.match(source, /dlsym\(loader, "modloader_get_mod"\)/);
      assert.match(source, /requireMod\(&coreInfo, MatchType_IdOnly\)/);
      assert.match(source, /getMod\(&coreInfo, MatchType_IdOnly\)/);
      assert.match(source, /dlsym\(core\.handle, "RiftPulseCoreRegisterModule"\)/);
      assert.match(source, new RegExp("RegisterWithCore\\(\"" + module + "\"\\)"));
    });

    test(gameVersion + " " + module + " QMOD exists", () => {
      const kind = module.toUpperCase();
      const qmod = path.join(root, "public", "downloads", "RiftPulse-Quest-" + gameVersion + "-" + kind + "-0.7.9.qmod");
      assert.ok(fs.existsSync(qmod), "Missing packaged module QMOD " + qmod);
      assert.ok(fs.statSync(qmod).size > 1000);
    });
  }

  test(gameVersion + " Core QMOD exists", () => {
    const qmod = path.join(root, "public", "downloads", "RiftPulse-Quest-" + gameVersion + "-Core-0.7.9.qmod");
    assert.ok(fs.existsSync(qmod));
    assert.ok(fs.statSync(qmod).size > 1000);
  });
}

const questReleaseScript = read("package-quest-modular-0.7.9.ps1");
test("Quest QMOD release writer emits UTF-8 JSON without BOM and validates it", () => {
  assert.match(questReleaseScript, /UTF8Encoding\(\$false\)/);
  assert.match(questReleaseScript, /WriteAllText\(\$modPath/);
  assert.match(questReleaseScript, /WriteAllText\(\$qpmPath/);
  assert.match(questReleaseScript, /WriteAllText\(\(Join-Path \$moduleStage 'mod\.json'\)/);
  assert.match(questReleaseScript, /QMOD manifest has UTF-8 BOM/);
  assert.doesNotMatch(questReleaseScript, /Set-Content[^\r\n]*-Encoding utf8/);
});