import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const [main, bsr, audio, menuLayout] = await Promise.all([
  readFile(resolve(root, "mods/quest-1.45.3/src/main.cpp"), "utf8"),
  readFile(resolve(root, "mods/quest-1.45.3/src/bsr_panel.inc"), "utf8"),
  readFile(resolve(root, "mods/quest-1.45.3/src/audio-runtime.inc"), "utf8"),
  readFile(resolve(root, "mods/quest-1.45.3/src/menu-layout-port.inc"), "utf8"),
]);

function extractBlock(source, signature) {
  const start = source.indexOf(signature);
  assert.notEqual(start, -1, `Missing function: ${signature}`);
  const open = source.indexOf("{", start);
  assert.notEqual(open, -1, `Missing function body: ${signature}`);
  let depth = 0;
  for (let i = open; i < source.length; i += 1) {
    if (source[i] === "{") depth += 1;
    if (source[i] === "}") depth -= 1;
    if (depth === 0) return source.slice(start, i + 1);
  }
  assert.fail(`Unclosed function body: ${signature}`);
}

test("Quest 1.45.3 UI callbacks never register or attach Unity driver components", () => {
  assert.doesNotMatch(main + bsr, /StartQuestMenuRuntime/);
  assert.equal((bsr.match(/custom_types::Register::AutoRegister\(\);/g) ?? []).length, 1);
  assert.equal((bsr.match(/AddComponent<RiftPulse::BsrPanelDriver\*>\(\)/g) ?? []).length, 1);
  assert.equal((main.match(/AddComponent<RiftPulse::/g) ?? []).length, 0);

  const allUiSources = main + bsr + audio + menuLayout;
  const questButtonHelper = extractBlock(main, "static UnityEngine::UI::Button* CreateQuestUIButton(");
  assert.match(questButtonHelper, /BSML::Lite::CreateUIButton\([\s\S]*std::function<void\(\)>\{\}/);
  assert.match(questButtonHelper, /custom_types::MakeDelegate<UnityEngine::Events::UnityAction\*>\(onClick\)/);
  assert.match(questButtonHelper, /clickEvent->AddListener/);
  assert.equal(
    (allUiSources.match(/BSML::Lite::CreateUIButton\(/g) ?? []).length,
    1,
    "All RiftPulse button callbacks must be attached in the mod, not inside BSML",
  );

  const pairing = extractBlock(main, "static void PairingButtonClicked() {");
  const chat = extractBlock(main, "static void ShowWorldChatPanel() {");
  const queue = extractBlock(bsr, "static void ShowBsrQueuePanel() {");
  const callbacks = [
    pairing,
    extractBlock(main, "static void CheckPairingStatus() {"),
    extractBlock(main, "static void ToggleChat() {"),
    extractBlock(main, "static void ToggleBsr() {"),
    extractBlock(main, "static void ToggleAudioModule() {"),
    chat,
    queue,
    extractBlock(main, "static void ShowModuleSettingsPage() {"),
    extractBlock(audio, "static void ShowAudioSettingsPage() {"),
    extractBlock(main, "static void ShowBsrSettingsPage() {"),
  ];
  for (const callback of callbacks) {
    assert.doesNotMatch(callback, /AutoRegister|AddComponent|EnsureBsrPanelDriver|EnsureWorldChatDriver|StartQuestMenuRuntime/);
  }

  const registration = extractBlock(bsr, "static void EnsureQuestCustomTypesRegistered() {");
  const delegatePrime = registration.indexOf(
    "DelegateWrapperStatic<void>::__registration_instance_DelegateWrapperStatic.name()",
  );
  const registerTypes = registration.indexOf("custom_types::Register::AutoRegister()");
  assert.notEqual(delegatePrime, -1, "UnityAction void() delegate type must be instantiated explicitly");
  assert.ok(delegatePrime < registerTypes, "UnityAction delegate wrapper must be added before AutoRegister runs");

  const startup = extractBlock(main, "MOD_EXTERN_FUNC void late_load() noexcept {");
  assert.match(startup, /EnsureQuestCustomTypesRegistered\(\)/);
  assert.ok(
    startup.indexOf("EnsureQuestCustomTypesRegistered()") < startup.indexOf("BSML::Init()"),
    "CustomTypes callback wrappers must be registered before BSML initializes",
  );
  assert.match(startup, /ScheduleDeferredQuestStartup\(\)/);
  const menuBuild = extractBlock(main, "static void BuildRiftPulseMenu(");
  assert.match(menuBuild, /EnsureBsrPanelDriver\(\)/);
  assert.match(main, /static void EnsureBsrPanelDriver\(\);/);
  assert.doesNotMatch(startup, /EnsureBsrPanelDriver|AddComponent/);
  assert.doesNotMatch(startup, /EnsureWorldChatDriver/);
  assert.match(bsr, /UpdateWorldChatRuntime\(\);/);
  assert.match(bsr, /TryScheduleQuestPanelStartup\(\);/);
  assert.match(main, /CreateImage\(mainMenuRoot, pageSprite/);
  assert.match(main, /CreateScrollableSettingsContainer\(pageHostRaw->get_transform\(\)\)/);
  assert.match(main, /DisableQuestViewControllerBackplate\(viewController\)/);
});
test("Quest 1.45.3 destroys the complete dedicated BSML submenu host on Back", () => {
  const beginStart = main.lastIndexOf("static UnityEngine::GameObject* BeginQuestSettingsSubmenu(");
  const begin = extractBlock(main.slice(beginStart), "static UnityEngine::GameObject* BeginQuestSettingsSubmenu(");
  assert.match(begin, /CreateImage\(mainMenuRoot, pageSprite/);
  assert.match(begin, /CreateScrollableSettingsContainer\(pageHostRaw->get_transform\(\)\)/);
  assert.match(main, /ResolveQuestSettingsSubmenuRoot\(/);
  assert.match(begin, /questSettingsPageRoot = ResolveQuestSettingsSubmenuRoot\(container\)/);
  assert.match(main, /auto parent = topLevel->get_parent\(\)/);
  assert.match(begin, /hostImage->set_raycastTarget\(false\)/);
  const destroy = extractBlock(main, "static void DestroyQuestSettingsSubmenuPage() {");
  assert.match(destroy, /oldPage->SetActive\(false\)/);
  assert.match(destroy, /UnityEngine::Object::Destroy\(oldPage\)/);
});

test("Quest 1.45.3 Configure labels are not rewritten during menu refresh", () => {
  const refresh = extractBlock(main, "static void RefreshModuleButtons() {");
  assert.doesNotMatch(refresh, /BSML::Lite::SetButtonText/);
  assert.match(refresh, /chatButton->set_interactable\(true\)/);
  assert.match(refresh, /bsrButton->set_interactable\(true\)/);
  assert.match(refresh, /audioButton->set_interactable\(true\)/);
});

test("Quest 1.45.3 BSR startup falls back to defaults and retries failed module settings", () => {
  const loadSettings = extractBlock(main, "static void LoadModuleSettings() {");
  const failure = loadSettings.slice(
    loadSettings.indexOf("if (status < 200 || status >= 300) {"),
    loadSettings.indexOf("chatEnabled = JsonModuleEnabled"),
  );
  assert.match(failure, /ScheduleModuleSettingsRetry\(\)/);
  const retry = extractBlock(main, "static void ScheduleModuleSettingsRetry() {");
  assert.match(retry, /questModuleSettingsLoaded = true/);
  assert.match(retry, /moduleSettingsRetryAt/);
  assert.match(bsr, /moduleSettingsRetryAt > 0\.0f/);
  assert.match(bsr, /LoadModuleSettings\(\)/);
});
