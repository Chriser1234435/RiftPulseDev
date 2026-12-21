import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const variants = ["quest", "quest-1.45.3"];

function section(source, startMarker, endMarker, label) {
  const start = source.indexOf(startMarker);
  assert.notEqual(start, -1, label + " start missing");
  const end = source.indexOf(endMarker, start);
  assert.ok(end > start, label + " end marker missing");
  return source.slice(start, end);
}

function functionBlock(source, signature, label) {
  const start = source.indexOf(signature);
  assert.notEqual(start, -1, label + " missing");
  const open = source.indexOf("{", start);
  assert.notEqual(open, -1, label + " body missing");
  let depth = 0, state = "code", escaped = false;
  for (let i = open; i < source.length; i += 1) {
    const c = source[i], next = source[i + 1] ?? "";
    if (state === "line") { if (c === "\\n") state = "code"; continue; }
    if (state === "block") { if (c === "*" && next === "/") { state = "code"; i += 1; } continue; }
    if (state === "string" || state === "char") {
      if (escaped) { escaped = false; continue; }
      if (c === "\\\\") { escaped = true; continue; }
      if (state === "string" && c === '"') state = "code";
      else if (state === "char" && c === "'") state = "code";
      continue;
    }
    if (c === "/" && next === "/") { state = "line"; i += 1; continue; }
    if (c === "/" && next === "*") { state = "block"; i += 1; continue; }
    if (c === '"') { state = "string"; continue; }
    if (c === "'") { state = "char"; continue; }
    if (c === "{") depth += 1;
    else if (c === "}" && --depth === 0) return source.slice(start, i + 1);
  }
  assert.fail(label + " is not closed");
}

for (const variant of variants) {
  const [main, bsr] = await Promise.all([
    readFile(resolve(root, "mods", variant, "src/main.cpp"), "utf8"),
    readFile(resolve(root, "mods", variant, "src/bsr_panel.inc"), "utf8"),
  ]);

  test(variant + " Chat settings expose only width, height and text size", () => {
    const page = section(
      main,
      "static void ShowChatPanelSettingsPage() {",
      "static TMPro::TMP_FontAsset* ResolveWorldChatFont() {",
      variant + " Chat settings",
    );
    assert.equal((page.match(/CreateSliderSetting\(/g) ?? []).length, 3);
    for (const key of ["WIDTH", "HEIGHT", "TEXT SIZE"]) {
      assert.ok(page.includes(key), "missing " + key);
    }
    assert.doesNotMatch(page, /EDIT LOBBY|EDIT IN-GAME|PROFILE|ROTATION|PADDING|LEFT \/ RIGHT|UP \/ DOWN|DISTANCE|SMALL|NORMAL|BIG|TWITCH|TIKTOK|YOUTUBE/i);
  });

  test(variant + " BSR settings expose width, height and request rules only", () => {
    const page = section(
      main,
      "static void ShowBsrSettingsPage() {",
      "static void GeneratePairingCode();",
      variant + " BSR settings",
    );
    assert.equal((page.match(/CreateSliderSetting\(/g) ?? []).length, 4);
    assert.equal((page.match(/CreateStringSetting\(/g) ?? []).length, 1);
    for (const key of ["WIDTH", "HEIGHT", "REQUEST RULES", "CHAT COMMAND", "REQUESTER COOLDOWN", "MAX SONGS PER VIEWER"]) {
      assert.ok(page.includes(key), "missing " + key);
    }
    assert.doesNotMatch(page, /EDIT LOBBY|EDIT IN-GAME|PROFILE|ROTATION|LEFT \/ RIGHT|UP \/ DOWN|DISTANCE|OPEN SONG REQUEST QUEUE|RE-CENTER REQUEST PANEL/i);
    assert.equal((main.match(/static void ShowBsrSettingsPage\(\) \{/g) ?? []).length, 1);
    assert.equal((main.match(/static void SaveBsrSettings\(bool closePage\) \{/g) ?? []).length, 1);
  });

  test(variant + " floating Chat and BSR panels use shared placements across scenes", () => {
    assert.match(main, /RiftPulseSharedDataFile\("riftpulse-world-chat-position-shared-v7\.dat"/);
    assert.match(main, /RiftPulseSharedDataFile\("riftpulse-world-chat-settings-shared-v7\.dat"/);
    assert.match(bsr, /RiftPulseDataFile\("riftpulse-bsr-panel-pose-shared-v8\.dat"\)/);
    assert.match(main, /worldChatPanelRequested/);
    assert.match(main, /worldChatPanelReadyAt/);
    assert.match(bsr, /worldBsrPanelRequested/);
    assert.match(bsr, /worldBsrPanelReadyAt/);
    const profileSwitch = bsr.match(/static void SwitchBsrPlacementProfileIfNeeded\(\) \{[\s\S]*?\n\}/)?.[0] ?? "";
    assert.ok(profileSwitch.length > 0, "BSR scene-switch helper missing");
    assert.match(profileSwitch, /worldBsrProfileInitialized = true/);
    assert.doesNotMatch(profileSwitch, /Destroy\(|WriteBsrPanelPoseToDisk\(|worldBsrPose = BsrPanelPose/);
  });

  test(variant + " enabled Chat and BSR panels are scheduled after account settings load", () => {
    const startup = section(
      main,
      "static void TryScheduleQuestPanelStartup() {",
      "void RiftPulse::ChatPanelDriver::Update()",
      variant + " startup scheduler",
    );
    assert.match(startup, /if \(moduleInstalledChat && chatEnabled && !worldChatPanelRequested\)/);
    assert.match(startup, /worldChatPanelRequested = true/);
    assert.match(startup, /if \(moduleInstalledBsr && bsrEnabled && !worldBsrPanelRequested\)/);
    assert.match(startup, /worldBsrPanelRequested = true/);
    assert.match(main, /questModuleSettingsLoaded = true/);
  });

  test(variant + " startup initializes the persistent driver without opening the menu", () => {
    const startup = section(
      main,
      "MOD_EXTERN_FUNC void late_load() noexcept {",
      "\n}",
      variant + " late_load",
    );
    if (variant === "quest") {
      assert.match(startup, /ScheduleDeferredQuestStartup\(\)/);
      assert.doesNotMatch(startup, /StartQuestMenuRuntime|AddComponent/);
    } else {
      assert.match(startup, /EnsureQuestCustomTypesRegistered\(\)/);
      assert.match(startup, /ScheduleDeferredQuestStartup\(\)/);
      assert.doesNotMatch(startup, /EnsureBsrPanelDriver|AddComponent/);
    }
  });
}

for (const variant of variants) {
  test(variant + " persistent driver waits for Unity scene and XR camera readiness", async () => {
    const main = await readFile(resolve(root, "mods", variant, "src/main.cpp"), "utf8");
    const deferred = section(main, "static void RunDeferredQuestStartup() {", "static void ScheduleDeferredQuestStartup()", variant + " deferred startup");
    assert.match(deferred, /Application::get_isPlaying/);
    assert.match(deferred, /SceneManager::get_sceneCount\(\) <= 0/);
    assert.match(deferred, /Camera::get_main\(\)/);
    assert.match(deferred, /deferredQuestStartupStableFrames < 4/);
    assert.match(deferred, /EnsureBsrPanelDriver\(\)|StartQuestMenuRuntime\(\)/);
    assert.match(deferred, /Application::remove_onBeforeRender/);
    const scheduler = section(main, "static void ScheduleDeferredQuestStartup() {", "MOD_EXTERN_FUNC void late_load()", variant + " deferred scheduler");
    assert.match(scheduler, /Application::add_onBeforeRender/);
    const lateLoad = section(main, "MOD_EXTERN_FUNC void late_load() noexcept {", "\n}", variant + " late_load");
    assert.match(lateLoad, /ScheduleDeferredQuestStartup\(\)/);
    assert.doesNotMatch(lateLoad, /EnsureBsrPanelDriver|StartQuestMenuRuntime|AddComponent/);
  });
}
 
for (const variant of variants) {
  const [main, bsr] = await Promise.all([
    readFile(resolve(root, "mods", variant, "src/main.cpp"), "utf8"),
    readFile(resolve(root, "mods", variant, "src/bsr_panel.inc"), "utf8"),
  ]);

  test(variant + " Quest world-space panels use PCVR-calibrated XR origin", () => {
    const anchor = section(main, "static UnityEngine::Vector3 WorldChatAnchorPosition(", "static void LoadWorldChatSettings()", variant + " XR anchor");
    assert.match(anchor, /trackedHeadHeight/);
    assert.match(anchor, /get_localPosition\(\)/);
    assert.match(anchor, /localHeadHeight = 1\.6f/);
  });

  test(variant + " Chat placement saves against the panel creation camera basis", () => {
    const create = section(main, "static bool CreateWorldChatPanel() {", "static size_t FindMatchingJsonArrayEnd(", variant + " Chat panel creation");
    const save = section(main, "static void SaveWorldChatPlacement() {", "static bool LoadWorldChatPlacement(", variant + " Chat placement persistence");
    assert.match(create, /worldChatPoseAnchor = cameraPosition/);
    assert.match(create, /worldChatPoseBasisCaptured = true/);
    assert.match(main, /auto origin = transform->get_root\(\)/);
    assert.match(main, /coordinateFrame != 6/);
    assert.ok(main.includes("textObject->SetActive(false)"));
    assert.match(main, /const bool hasFont = worldChatText->get_font\(\) != nullptr/);
    assert.match(bsr, /label->set_font\(font\)/);
    assert.match(bsr, /object->SetActive\(true\)/);
    assert.match(main, /TMP_FontAsset\* fallback = nullptr/);
    assert.match(bsr, /EnsureQuestFloatingPanelFonts\(\)/);
    assert.doesNotMatch(bsr, /UpdateWorldAudioRuntime\(\)/);
    assert.match(create, /RiftPulse Quest Chat Title/);
    assert.match(create, /Waiting for your stream messages/);
    assert.match(save, /if \(!worldChatPoseBasisCaptured\) return/);
    assert.match(save, /worldChatPoseAnchor/);
    assert.match(save, /worldChatPoseCameraRotation/);
    assert.doesNotMatch(save, /Camera::get_main/);
  });

  test(variant + " chat feed retains title and waiting state when response fields are absent", () => {
    const render = section(main, "static void RenderWorldChatFeed(const std::string& response) {", "#include \"audio-runtime.inc\"", variant + " chat feed renderer");
    assert.match(render, /enabledMatch/);
    assert.match(render, /hasEnabledField/);
    assert.match(render, /: chatEnabled/);
    assert.match(render, /if \(output\.empty\(\)\)/);
    assert.match(render, /No messages yet\. Your chat will appear here/);
  });

  test(variant + " BSR placement saves against the panel creation camera basis", () => {
    const create = section(bsr, "static bool EnsureBsrQueuePanel() {", "static void RecenterBsrQueuePanel()", variant + " BSR panel creation");
    const save = section(bsr, "static void SaveBsrPanelPose() {", "static void SetBsrPanelStatus(", variant + " BSR pose persistence");
    assert.match(create, /worldBsrPoseAnchor = cameraPosition/);
    assert.match(create, /worldBsrPoseRight = right/);
    assert.match(create, /worldBsrPoseForward = forward/);
    assert.match(create, /worldBsrPoseBaseRotation = baseRotation/);
    assert.match(save, /if \(!worldBsrPoseBasisCaptured\) return/);
    assert.match(save, /worldBsrPoseBaseRotation/);
    assert.doesNotMatch(save, /Camera::get_main/);
  });

  test(variant + " Configure actions remain strongly rooted after submenu close", () => {
    assert.ok(main.includes("questButtonActionRoots.push_back(actionHandle)"));
    assert.ok(main.includes("std::vector<uint32_t> questButtonActionRoots") || main.includes("std::vector<Il2CppGCHandle> questButtonActionRoots"));
    assert.ok(main.includes("gchandle_new(") && main.includes("clickAction"));
    assert.ok(!main.includes("PruneQuestButtonActionRoots") && !main.includes("gchandle_new_weakref") && !main.includes("gchandle_get_target"));
    assert.ok(main.includes("clickEvent->AddListener(clickAction)"));
    assert.ok(main.includes("chatButton->set_interactable(true)"));
    assert.ok(main.includes("bsrButton->set_interactable(true)"));
    assert.ok(main.includes("audioButton->set_interactable(true)"));
    const close = section(main, "static void CloseQuestSettingsSubmenu() {", "static UnityEngine::GameObject* BeginQuestSettingsSubmenu(", variant + " submenu close");
    assert.ok(close.includes("questSettingsPageActive = false"));
    assert.ok(close.includes("SetActive(true)"));
    assert.ok(close.includes("chatSettingsSwitchButton = nullptr"));
    assert.ok(close.includes("bsrSettingsSwitchButton = nullptr"));
    assert.ok(close.includes("audioSettingsSwitchButton = nullptr"));
    assert.ok(close.indexOf("audioSettingsSwitchButton = nullptr") < close.indexOf("DestroyQuestSettingsSubmenuPage()"));
    const destroy = section(main, "static void DestroyQuestSettingsSubmenuPage() {", "static void CloseQuestSettingsSubmenu()", variant + " settings page teardown");
    assert.ok(destroy.includes("oldPage->SetActive(false)"));
  });
}
