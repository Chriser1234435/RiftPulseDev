import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const read = (path) => readFile(resolve(root, path), "utf8");

const [pairing, chatBsml, bsrBsml, audioBsml, flow, chat, song, plugin, config, audioRuntime] =
  await Promise.all([
    read("mods/pcvr/pairing.bsml"),
    read("mods/pcvr/chatsettings.bsml"),
    read("mods/pcvr/bsrsettings.bsml"),
    read("mods/pcvr/audioSettings.bsml"),
    read("mods/pcvr/RiftPulseFlowCoordinator.cs"),
    read("mods/pcvr/RiftPulseChatPanel.cs"),
    read("mods/pcvr/RiftPulseSongRequestPanel.cs"),
    read("mods/pcvr/Plugin.cs"),
    read("mods/pcvr/RiftPulsePcvrConfig.cs"),
    read("mods/pcvr/RiftPulseAudioRuntime.cs"),
  ]);

test("PCVR main menu uses separate curved Device Link and module panels", () => {
  for (const id of ["riftPulseRoot", "deviceLinkColumn", "moduleHub", "moduleCards", "moduleHeader"]) {
    assert.match(pairing, new RegExp('id="' + id + '"'));
  }
  assert.doesNotMatch(pairing, /poweredByPanel|POWERED BY|INFORMATION/);
  assert.equal((pairing.match(/bg="round-rect-panel"/g) || []).length, 2);
  assert.match(flow, /SetColumnLayout\(_deviceLinkColumn/);
  assert.match(flow, /SetColumnLayout\(_moduleHub/);
  assert.match(flow, /TintDarkPanel\(_deviceLinkColumn\)/);
  assert.match(flow, /TintDarkPanel\(_moduleHub\)/);
  assert.doesNotMatch(flow, /SetTitle\("RiftPulse"\)/);
});

test("chat settings expose working spatial and rotation controls in a scrollable dark column", () => {
  assert.match(chatBsml, /<scrollable-settings-container/);
  assert.match(chatBsml, /bg="round-rect-panel"/);
  for (const key of ["panel-x", "panel-y", "panel-z", "chat-panel-rotation-x", "chat-panel-rotation-y", "chat-panel-rotation-z", "panel-width", "panel-height"]) {
    assert.match(chatBsml, new RegExp('value="' + key + '"'));
  }
  for (const key of ["chat-panel-rotation-x", "chat-panel-rotation-y", "chat-panel-rotation-z"]) {
    assert.match(flow, new RegExp('UIValue\\("' + key + '"\\)'));
  }
  assert.doesNotMatch(chatBsml, /CHAT PANEL ROTATION/);
});

test("BSR settings combine position, rotation, command, and queue protection", () => {
  assert.match(bsrBsml, /<scrollable-settings-container/);
  for (const key of ["bsr-panel-x", "bsr-panel-y", "bsr-panel-z", "bsr-panel-rotation-x", "bsr-panel-rotation-y", "bsr-panel-rotation-z", "bsr-panel-width", "bsr-panel-height", "bsr-command", "bsr-cooldown", "bsr-queue-limit"]) {
    assert.match(bsrBsml, new RegExp('value="' + key + '"'));
  }
  assert.match(bsrBsml, /VIEWER COMMAND &amp; QUEUE PROTECTION/);
});

test("audio settings avoid the unsupported slider-inside-horizontal nesting", () => {
  assert.match(audioBsml, /<scrollable-settings-container/);
  assert.doesNotMatch(audioBsml, /<horizontal[^>]*>[\s\S]*?<slider-setting/);
  for (const action of ["test-follow", "test-subscription", "test-gift", "test-bits", "test-super-chat", "test-super-sticker", "test-raid", "test-like", "test-share", "test-member-join", "test-donation"]) {
    assert.match(audioBsml, new RegExp('on-click="' + action + '"'));
  }
});

test("chat, BSR, and audio settings normalize slider rows inside one panel", () => {
  assert.match(flow, /class RiftPulseSettingsLayout/);
  assert.match(flow, /layout\.preferredHeight = 7\.5f/);
  assert.match(flow, /label\.fontSizeMax = 2\.8f/);
  for (const id of ["chatSettingsRoot", "bsrSettingsRoot", "audioSettingsRoot"]) {
    assert.match(flow, new RegExp('UIComponent\\(\"' + id + '\"\\)'));
  }
  assert.equal((chatBsml.match(/bg="round-rect-panel"/g) || []).length, 1);
  assert.equal((bsrBsml.match(/bg="round-rect-panel"/g) || []).length, 1);
  assert.doesNotMatch(chatBsml, /CHAT PANEL SETTINGS/);
  assert.doesNotMatch(bsrBsml, /SONG REQUEST SETTINGS/);
});
test("website module toggles sync into the running game without reopening the mod menu", () => {
  assert.ok(plugin.includes("AddComponent<RiftPulseModuleSettingsWatcher>()"));
  assert.ok(plugin.includes("class RiftPulseModuleSettingsWatcher"));
  assert.ok(plugin.includes("ActivePairingView?.PollAccountSettingsIfDue()"));
  assert.ok(flow.includes("internal void PollAccountSettingsIfDue()"));
  assert.ok(flow.includes("Time.realtimeSinceStartup + 3f"));
  assert.ok(flow.includes("LoadAccountModuleSettings(quiet: true)"));
});

test("audio module changes refresh immediately and the fallback poll is five seconds", () => {
  assert.ok(flow.includes("RiftPulseAudioRuntime.RefreshNow()"));
  assert.ok(audioRuntime.includes("_nextConfigRefreshAt = Time.realtimeSinceStartup + 5f;"));
});

test("BSR selected-song details are separated from action buttons and use clean labels", () => {
  assert.ok(song.includes("SELECT A REQUEST"));
  assert.ok(song.includes("_panelHeight * 0.17f"));
  assert.ok(song.includes("selected ? \"> \" : \"  \""));
  assert.doesNotMatch(song, /�/);
});
test("BSR queue keeps detail actions closed until a viewer row is selected", () => {
  assert.match(song, /private void SetDetailPaneVisible\(bool visible\)/);
  assert.match(song, /else if \(_selectedIndex < 0 \|\| _selectedIndex >= visible.Count\)/);
  assert.match(song, /_instance\._selectedIndex = -1;/);
  assert.match(song, /_nextPollAt = Time\.realtimeSinceStartup \+ 1\.25f;/);
  assert.match(song, /SetActionButtons\(false\)/);
  assert.match(song, /gameObject\.SetActive\(enabled\)/);
});

test("audio event settings can render before event defaults are loaded", async () => {
  assert.match((await read("mods/pcvr/RiftPulseAudioRuntime.cs")), /if \(events == null\) return null;/);
});
test("PCVR settings and both panel poses are consolidated in config.json", () => {
  assert.match(config, /public int version = 1/);
  for (const key of ["chatLobby", "chatInGame", "bsrLobby", "bsrInGame", "modules"]) {
    assert.match(config, new RegExp("public RiftPulse.* " + key + " ="));
  }
  assert.match(config, /JsonUtility\.ToJson\(_data, true\)/);
  assert.match(config, /CleanupMigratedFiles\(\)/);
  assert.match(config, /credential deliberately remain separate/);
  assert.match(chat, /SaveChatPlacement/);
  assert.match(song, /SaveBsrPlacement/);
  assert.match(flow, /SaveModules/);
});
test("every PCVR BSML click action and bound value is registered", () => {
  const views = [pairing, chatBsml, bsrBsml, audioBsml];
  const actions = new Set([...flow.matchAll(/\[UIAction\("([^"]+)"\)\]/g)].map((match) => match[1]));
  const values = new Set([...flow.matchAll(/\[UIValue\("([^"]+)"\)\]/g)].map((match) => match[1]));
  for (const view of views) {
    for (const match of view.matchAll(/on-click="([^"]+)"/g)) {
      assert.ok(actions.has(match[1]), "Missing UIAction: " + match[1]);
    }
    for (const match of view.matchAll(/value="([^"]+)"/g)) {
      if (match[1].includes("-") && !match[1].startsWith("http")) {
        assert.ok(values.has(match[1]), "Missing UIValue: " + match[1]);
      }
    }
  }
});
test("fresh PCVR installs start chat and BSR at their new default positions", () => {
  assert.match(plugin, /RiftPulseChatPanel\.Initialize\(\);\s*RiftPulseSongRequestPanel\.Initialize\(\);/);
  assert.match(chat, /private static float _y = 2\.05f;/);
  assert.match(chat, /private static float _z = 2\.35f;/);
  assert.match(song, /new Vector3\(0\.25f, 3\.15f, 3\.5f\)/);
  assert.match(chat, /private bool _chatEnabled = true;/);
  assert.match(song, /private bool _moduleEnabled = true;/);
  assert.match(config, /legacyDefault/);
  assert.match(config, /ReadValues\(fileName\)/);
  assert.match(config, /text\.Split\(new\[\]/);
  assert.ok(config.includes("if (!gameplay)"));
  assert.match(config, /new Vector3\(0f, 2\.05f, 2\.35f\)/);
  assert.match(config, /new Vector3\(0\.25f, 3\.15f, 3\.5f\)/);
});

test("SongCore map state and hash lookup use static API members", () => {
  assert.match(song, /GetProperty\("AreSongsLoaded", flags\)\?\.GetValue\(null, null\)/);
  assert.match(song, /GetProperty\("AreSongsLoading", flags\)\?\.GetValue\(null, null\)/);
  assert.match(song, /GetMethod\("GetLevelByHash", flags, null, new\[\] \{ typeof\(string\) \}, null\)/);
  assert.doesNotMatch(song, /GetProperty\("AreSongsLoaded", instanceFlags\)/);
});

test("BSR queue includes BACK navigation, corrected tab colors, and cover-art CDN fallback", () => {
  assert.match(song, /"BACK".*ShowQueueTab/);
  assert.match(song, /_backButton\.gameObject\.SetActive\(_showingHistory \|\| _showingBlocklist\)/);
  assert.match(song, /https:\/\/cdn\.beatsaver\.com\//);
  assert.match(song, /RiftPulse BSR Detail Card/);
});