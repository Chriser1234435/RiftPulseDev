import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";

const root = path.resolve(process.cwd(), "mods", "pcvr");
const read = (file) => fs.readFileSync(path.join(root, file), "utf8");

const coreProject = read("RiftPulse.Pcvr.csproj");
const corePlugin = read("Plugin.cs");
const registry = read("RiftPulseModuleRegistry.cs");
const feedRuntime = read("RiftPulseDeviceFeedRuntime.cs");
const flow = read("RiftPulseFlowCoordinator.cs");
const chatPanel = read("RiftPulseChatPanel.cs");
const chatProject = read("RiftPulse.Pcvr.Chat.csproj");
const bsrProject = read("RiftPulse.Pcvr.Bsr.csproj");
const audioProject = read("RiftPulse.Pcvr.Audio.csproj");
const chatModule = read("ChatModulePlugin.cs");
const bsrModule = read("BsrModulePlugin.cs");
const audioModule = read("AudioModulePlugin.cs");
const packageScript = fs.readFileSync(path.resolve(root, "..", "..", "package-pcvr-modular-0.7.0.ps1"), "utf8");

test("PCVR Core compiles the shared host and excludes optional BSR/Audio/color-picker implementations", () => {
  assert.match(coreProject, /RiftPulseModuleRegistry\.cs/);
  assert.match(coreProject, /RiftPulseTextureFactory\.cs/);
  assert.match(coreProject, /RiftPulseDeviceFeedRuntime\.cs/);
  assert.match(coreProject, /RiftPulsePcvrSceneContext\.cs/);
  assert.doesNotMatch(coreProject, /Compile Include="RiftPulseChatPanel\.cs"/);
  assert.doesNotMatch(coreProject, /Compile Include="RiftPulseSongRequestPanel\.cs"/);
  assert.doesNotMatch(coreProject, /Compile Include="RiftPulseAudioRuntime\.cs"/);
  assert.doesNotMatch(coreProject, /Compile Include="RiftPulseChatColorPicker\.cs"/);
  assert.match(chatProject, /RiftPulseChatPanel\.cs/);
  assert.match(chatProject, /RiftPulse\.Pcvr\.brand-assets\.twitch\.png/);
});

test("each PCVR module is a separate assembly referencing Core", () => {
  for (const [project, assembly, source] of [
    [chatProject, "RiftPulse.Pcvr.Chat", "RiftPulseChatColorPicker.cs"],
    [bsrProject, "RiftPulse.Pcvr.Bsr", "RiftPulseSongRequestPanel.cs"],
    [audioProject, "RiftPulse.Pcvr.Audio", "RiftPulseAudioRuntime.cs"],
  ]) {
    assert.ok(project.includes("<AssemblyName>" + assembly + "</AssemblyName>"), "wrong assembly: " + assembly);
    assert.ok(project.includes(source), "missing source: " + source);
    assert.match(project, /ProjectReference Include="RiftPulse\.Pcvr\.csproj"/);
  }
});

test("all PCVR assemblies embed BSIPA metadata and packages never ship loose manifests", () => {
  assert.match(coreProject, /LogicalName>RiftPulse\.Pcvr\.manifest\.json<\/LogicalName>/);
  for (const [project, resource] of [
    [chatProject, "RiftPulse.Pcvr.Chat.manifest.json"],
    [bsrProject, "RiftPulse.Pcvr.Bsr.manifest.json"],
    [audioProject, "RiftPulse.Pcvr.Audio.manifest.json"],
  ]) {
    assert.ok(project.includes('EmbeddedResource Include="' + resource + '"'), "missing embedded metadata: " + resource);
  }
  assert.match(packageScript, /GetManifestResourceNames\(\)/);
  assert.match(packageScript, /GetManifestResourceStream\(\$resourceName\)/);
  assert.match(packageScript, /looseManifests/);
  assert.doesNotMatch(packageScript, /Copy-Item \$spec\.Manifest/);
});

test("Core exposes a module registry and notifies the hub on load/unload", () => {
  assert.match(registry, /interface IRiftPulseModule/);
  assert.match(registry, /interface IRiftPulseChatModule/);
  assert.match(registry, /interface IRiftPulseBsrModule/);
  assert.match(registry, /interface IRiftPulseAudioModule/);
  assert.match(registry, /event Action\? ModulesChanged/);
  assert.match(registry, /ModulesChanged\?\.Invoke/);
  assert.match(registry, /Installed\.Add\(module\.Id, module\)/);
  assert.match(registry, /Installed\.Remove\(id\)/);
});

test("Core owns one menu entry and does not eagerly initialize floating module panels", () => {
  assert.match(corePlugin, /new MenuButton\("RiftPulse", ShowRiftPulse\)/);
  assert.doesNotMatch(corePlugin, /RiftPulseChatPanel\.Initialize\(\)/);
  assert.doesNotMatch(corePlugin, /RiftPulseSongRequestPanel\.Initialize\(\)/);
  assert.match(flow, /ApplyInstalledModuleCards\(\)/);
  assert.match(flow, /RiftPulseModuleRegistry\.IsInstalled\("chat"\)/);
  assert.match(flow, /RiftPulseModuleRegistry\.IsInstalled\("bsr"\)/);
  assert.match(flow, /RiftPulseModuleRegistry\.IsInstalled\("audio"\)/);
  assert.match(flow, /ModulesChanged \+= ApplyInstalledModuleCards/);
});

test("Chat and Audio subscribe independently to Core feed events and clean up when unloaded", () => {
  assert.match(chatPanel, /RiftPulseModuleRegistry\.IsInstalled\("chat"\)/);
  assert.match(chatModule, /RiftPulseDeviceFeedRuntime\.FeedReceived \+= OnFeedReceived/);
  assert.match(chatModule, /RiftPulseDeviceFeedRuntime\.FeedReceived -= OnFeedReceived/);
  assert.match(chatModule, /RiftPulseDeviceFeedRuntime\.FeedStatus \+= OnFeedStatus/);
  assert.match(chatModule, /RiftPulseDeviceFeedRuntime\.FeedStatus -= OnFeedStatus/);
  assert.match(audioModule, /RiftPulseDeviceFeedRuntime\.FeedReceived \+= OnFeedReceived/);
  assert.match(audioModule, /RiftPulseDeviceFeedRuntime\.FeedReceived -= OnFeedReceived/);
  assert.match(audioModule, /RiftPulseAudioRuntime\.ProcessFeed\(json\)/);
  assert.match(feedRuntime, /IsInstalled\("chat"\)/);
  assert.match(feedRuntime, /IsInstalled\("audio"\)/);
});

test("BSR and Audio feature implementations are owned by their respective modules", () => {
  assert.match(bsrModule, /IRiftPulseBsrModule/);
  assert.match(bsrModule, /RiftPulseSongRequestPanel\.Initialize\(\)/);
  assert.match(audioModule, /IRiftPulseAudioModule/);
  assert.match(audioModule, /RiftPulseAudioRuntime\.Update\(\)/);
  assert.match(audioModule, /RiftPulseAudioRuntime\.ProcessFeed\(json\)/);
});
