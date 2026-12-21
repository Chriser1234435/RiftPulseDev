import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";

const read = path => readFileSync(new URL(path, import.meta.url), "utf8");
const app = read("../../apps/web/src/App.tsx");
const audioSettings = read("../../apps/web/src/AudioSettings.tsx");
const audioApi = read("../../src/audio.ts");
const pcvrAudio = read("../../mods/pcvr/RiftPulseAudioRuntime.cs");
const pcvrAudioProject = read("../../mods/pcvr/RiftPulse.Pcvr.Audio.csproj");
const pcvrAudioManifest = read("../../mods/pcvr/RiftPulse.Pcvr.Audio.manifest.json");
const pcvrAudioPackage = read("../../package-pcvr-modular-0.8.4.ps1");
const pcvrBsr = read("../../mods/pcvr/RiftPulseSongRequestPanel.cs");
const pcvrTexture = read("../../mods/pcvr/RiftPulseTextureFactory.cs");
const questAudio = read("../../mods/quest/src/audio-runtime.inc");
const quest1453Audio = read("../../mods/quest-1.45.3/src/audio-runtime.inc");
const questBsr = read("../../mods/quest/src/bsr_panel.inc");
const questMain = read("../../mods/quest/src/main.cpp");
const quest1453Main = read("../../mods/quest-1.45.3/src/main.cpp");

test("live dashboard never speaks chat through browser speech synthesis", () => {
  assert.doesNotMatch(app, /speechSynthesis|SpeechSynthesisUtterance/);
  assert.doesNotMatch(app, /webTtsActive|webAudioRuntime/);
});

test("TTS preview and event-sound preview are queued to the paired game", () => {
  assert.match(audioSettings, /fetch\("\/api\/v1\/audio\/tts-preview"/);
  assert.match(audioSettings, /fetch\("\/api\/v1\/audio\/sound-preview"/);
  assert.match(audioSettings, /destination|paired Beat Saber device|game audio/i);
  assert.match(audioApi, /settings\.deviceTtsPreviewId = previewId/);
  assert.match(audioApi, /settings\.deviceSoundPreviewId = previewId/);
  assert.match(audioApi, /deviceTtsPreviewId: typeof moduleSettings\.deviceTtsPreviewId/);
  assert.match(audioApi, /deviceSoundPreviewId: typeof moduleSettings\.deviceSoundPreviewId/);
});

test("PCVR Chat and BSR route surfaces through shared baked RGBA textures", () => {
  assert.match(pcvrBsr, /private static Sprite GetSolidColorSprite\(Color color\)/);
  assert.match(pcvrBsr, /RiftPulseTextureFactory\.GetSolidColorSprite\(color\)/);
  assert.match(pcvrBsr, /panelSurfaceImage\.sprite = GetSolidColorSprite\(panelSurfaceColor\)/);
  assert.match(pcvrBsr, /background\.sprite = GetSolidColorSprite/);
  assert.match(pcvrBsr, /image\.sprite = GetSolidColorSprite/);
  assert.ok(pcvrBsr.includes("inheritedImage is ImageViewBase"));
  assert.ok(pcvrBsr.includes("inheritedImage.gameObject.SetActive(false)"));
  assert.match(pcvrTexture, /Texture2D\(4, 4, TextureFormat\.RGBA32, false\)/);
  assert.match(pcvrTexture, /texture\.SetPixels32\(pixels\)/);
  assert.match(pcvrTexture, /image\.sprite = GetSolidColorSprite\(color\)/);
  assert.match(pcvrTexture, /image\.color = Color\.white/);
  assert.match(pcvrTexture, /Resources\.FindObjectsOfTypeAll<Material>\(\)/);
  assert.match(pcvrTexture, /candidate\.name, "UINoGlow"/);
  assert.doesNotMatch(pcvrTexture, /Shader\.Find\("UI\/Default"\)|ApplyPanelBackgrounds/);
});test("PCVR previews and live TTS use the in-game audio runtime", () => {
  assert.match(pcvrAudio, /System\.Speech\.Synthesis/);
  assert.match(pcvrAudio, /deviceTtsPreviewId/);
  assert.match(pcvrAudio, /deviceSoundPreviewId/);
  assert.match(pcvrAudio, /PlaySoundPreview\(/);
  assert.match(pcvrAudio, /PlayOrLoadSound\(/);
});

for (const [label, source] of [["Quest 1.40.8", questAudio], ["Quest 1.45.3", quest1453Audio]]) {
  test(`${label} speaks live chat in-game and queues TTS messages`, () => {
    const speakIndex = source.indexOf("if (!skipTts && shouldSpeak && !text.empty())");
    const earlyReturnIndex = source.indexOf("if (!isEvent) return;", speakIndex);
    assert.ok(speakIndex >= 0, "game-side TTS eligibility check exists");
    assert.ok(earlyReturnIndex > speakIndex, "chat returns only after the local TTS path");
    assert.match(source, /TextToSpeech\.QUEUE_ADD/);
    assert.match(source, /SpeakWorldAudioText\(spoken/);
  });

  test(`${label} receives TTS and sound previews through paired-device config`, () => {
    assert.match(source, /deviceTtsPreviewId/);
    assert.match(source, /TestWorldAudioTtsPreview\(\)/);
    assert.match(source, /deviceSoundPreviewId/);
    assert.match(source, /ProcessWorldAudioMessage\(preview, true\)/);
  });
}
test("Quest 1.40.8 background driver polls audio/feed without opening Chat", () => {
  const start = questBsr.indexOf("void RiftPulse::BsrPanelDriver::Update() {");
  const end = questBsr.indexOf("\n}", start);
  assert.ok(start >= 0 && end > start, "persistent BSR driver update exists");
  const update = questBsr.slice(start, end);
  const visualPanelGate = update.indexOf("if (!worldBsrPanelRequested) return;");
  assert.ok(update.includes("UpdateWorldChatRuntime()"), "persistent driver refreshes the shared Chat/Audio feed runtime");
  assert.ok(update.includes("PollWorldChatPanel()"), "persistent driver polls chat/events for TTS and alerts");
  assert.ok(visualPanelGate < 0 || update.indexOf("PollWorldChatPanel()") < visualPanelGate,
    "audio feed polling runs before the optional visual BSR panel gate");
});

test("Quest 1.45.3 polls live audio feed before the visual Chat panel gate", () => {
  const start = quest1453Main.indexOf("static void UpdateWorldChatRuntime() {");
  const end = quest1453Main.indexOf("\n}", start);
  assert.ok(start >= 0 && end > start, "shared chat/audio runtime update exists");
  const update = quest1453Main.slice(start, end);
  assert.ok(update.includes("UpdateWorldAudioRuntime()"), "persistent driver refreshes in-game audio config");
  assert.ok(update.includes("PollWorldChatPanel()"), "background path polls chat/events for TTS and alerts");
  assert.ok(update.indexOf("PollWorldChatPanel()") < update.indexOf("if (worldChatNeedsReposition)"),
    "live audio feed poll runs before visual-panel creation and its early return");
  assert.doesNotMatch(update, /InitializeWorldChatPlacementProfile|gameplayProfile/,
    "shared Chat placement no longer resets when lobby/gameplay changes");
});
test("PCVR parses the complete device feed, audio config, and sound asset envelope with Json.NET", () => {
  assert.match(pcvrAudio, /JsonConvert\.DeserializeObject<FeedEnvelope>\(json\)/);
  assert.match(pcvrAudio, /JsonConvert\.DeserializeObject<AudioConfigEnvelope>\(json\)/);
  assert.match(pcvrAudio, /JsonConvert\.DeserializeObject<AudioBinaryEnvelope>\(json\)/);
  assert.doesNotMatch(pcvrAudio, /JsonUtility\.FromJson/);
  assert.match(pcvrAudio, /PCVR audio feed baseline established/);
  assert.match(pcvrAudio, /PCVR audio received/);
  assert.match(pcvrAudio, /PCVR audio config ready/);
});

test("PCVR Audio packages its missing Windows speech assembly with the plugin", () => {
  assert.match(pcvrAudioProject, /<Reference Include="System\.Speech">/);
  assert.match(pcvrAudioProject, /<HintPath>C:\\Windows\\Microsoft\.NET\\assembly\\GAC_MSIL\\System\.Speech/);
  assert.match(pcvrAudioProject, /<Private>true<\/Private>/);
  assert.match(pcvrAudioManifest, /Plugins\/System\.Speech\.dll/);
  assert.match(pcvrAudioPackage, /System\.Speech\.dll/);
  assert.match(pcvrAudioPackage, /Copy-Item \$systemSpeech \(Join-Path \$plugins 'System\.Speech\.dll'\)/);
  assert.match(pcvrAudioPackage, /\$spec\.Key -eq 'Audio'/);
  assert.match(pcvrAudioPackage, /Plugins\/System\.Speech\.dll/);
});

test("PCVR ships the Windows TTS runtime dependency with the Audio module", () => {
  assert.match(pcvrAudioProject, /<Reference Include="System\.Speech">[\s\S]*?<Private>true<\/Private>[\s\S]*?<\/Reference>/);
  assert.match(pcvrAudioPackage, /Copy-Item \$systemSpeech \(Join-Path \$plugins 'System\.Speech\.dll'\)/);
  assert.match(pcvrAudioPackage, /Plugins\/System\.Speech\.dll/);
  assert.match(pcvrAudioManifest, /Plugins\/System\.Speech\.dll/);
  assert.match(pcvrAudio, /System\.Speech\.Synthesis/);
});

test("PCVR Audio module reports feed/config/asset parsing and playback failures", () => {
  assert.match(pcvrAudio, /PCVR audio config request returned HTTP/);
  assert.match(pcvrAudio, /PCVR audio config ready/);
  assert.match(pcvrAudio, /PCVR audio could not parse the device feed/);
  assert.match(pcvrAudio, /PCVR audio received/);
  assert.match(pcvrAudio, /Could not load a custom sound/);
  assert.match(pcvrAudio, /Local TTS could not synthesize this message/);
});

const pcvrConfig = read("../../mods/pcvr/RiftPulsePcvrConfig.cs");
const pcvrFlowCoordinator = read("../../mods/pcvr/RiftPulseFlowCoordinator.cs");
const pcvrAudioPlugin = read("../../mods/pcvr/AudioModulePlugin.cs");

test("Quest standalone TTS waits for Android service initialization and retries queued speech", () => {
  for (const source of [questAudio, quest1453Audio]) {
    assert.match(source, /worldAudioTtsReadyAt = UnityEngine::Time::get_realtimeSinceStartup\(\) \+ 1\.5f/);
    assert.match(source, /worldAudioPendingSpeech\.push_back\(pending\)/);
    assert.match(source, /FlushWorldAudioPendingSpeech\(\)/);
    assert.match(source, /static void FlushWorldAudioPendingSpeech\(\)/);
  }
});

test("PCVR audio defaults on and upgrades older installs without disabling later user choice", () => {
  assert.match(pcvrConfig, /public int version = 8/);
  assert.match(pcvrConfig, /var enableAudioForV8 = _data\.version < 8/);
  assert.match(pcvrConfig, /public bool audio = true/);
  assert.match(pcvrFlowCoordinator, /private bool _audioPreviewEnabled = true/);
  assert.ok(pcvrAudioPlugin.includes("Enabled => !RiftPulsePcvrConfigStore.Data.modules.initialized || RiftPulsePcvrConfigStore.Data.modules.audio"));
});

test("Quest settings pages own the entire BSML scroll hierarchy on both targets", () => {
  for (const [source, usesResolvedHost] of [[questMain, false], [quest1453Main, true]]) {
    const beginStart = source.lastIndexOf("static UnityEngine::GameObject* BeginQuestSettingsSubmenu(");
    assert.ok(beginStart >= 0, "submenu implementation exists");
    const begin = source.slice(beginStart, source.indexOf("\n}", beginStart));
    assert.ok(begin.includes("CreateImage(mainMenuRoot, pageSprite"));
    assert.ok(begin.includes("CreateScrollableSettingsContainer(pageHostRaw->get_transform())"));
    assert.ok(begin.includes("hostImage->set_raycastTarget(false)"));
    if (usesResolvedHost) {
      assert.ok(begin.includes("questSettingsPageRoot = ResolveQuestSettingsSubmenuRoot(container)"));
    } else {
      assert.ok(begin.includes("questSettingsPageRoot = pageHostRaw"));
    }
  }
});

test("Quest Android TTS retry queue is flushed by each game-side audio update", () => {
  for (const source of [questAudio, quest1453Audio]) {
    const start = source.indexOf("static void UpdateWorldAudioRuntime() {");
    const end = source.indexOf("\n}", start);
    assert.ok(start >= 0 && end > start, "persistent audio update exists");
    const update = source.slice(start, end);
    assert.ok(update.includes("FlushWorldAudioPendingSpeech()"),
      "queued speech is retried while the game runs");
    assert.ok(update.indexOf("FlushWorldAudioPendingSpeech()") < update.indexOf("RefreshWorldAudioConfig()"),
      "speech flush happens before configuration refresh and later update work");
  }
});

test("PCVR AudioSources exist before completed async playback callbacks are drained", () => {
  const start = pcvrAudio.indexOf("internal static void Update()");
  const end = pcvrAudio.indexOf("\n        }", start);
  assert.ok(start >= 0 && end > start, "PCVR audio runtime update exists");
  const update = pcvrAudio.slice(start, end);
  const alertSource = update.indexOf('if (_alertSource == null) _alertSource = CreateAudioSource("RiftPulse Event Audio")');
  const ttsSource = update.indexOf('if (_ttsSource == null) _ttsSource = CreateAudioSource("RiftPulse Text To Speech")');
  const callbacks = update.indexOf("while (PendingMainThread.TryDequeue");
  assert.ok(alertSource >= 0 && ttsSource >= 0 && callbacks > alertSource && callbacks > ttsSource,
    "both persistent Unity sources are created before async callbacks play audio");
});
test("PCVR speech synthesis does not call Unity Mathf from its worker task", () => {
  assert.match(pcvrAudio, /var speechRate = Math\.Max\(-10, Math\.Min\(10,/);
  assert.match(pcvrAudio, /synthesizer\.Rate = speechRate;/);
  assert.doesNotMatch(pcvrAudio, /synthesizer\.Rate = Mathf\.Clamp/);
});
