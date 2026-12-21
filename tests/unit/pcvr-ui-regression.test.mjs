import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const read = (path) => readFile(resolve(root, path), "utf8");

const [pairing, chatBsml, bsrBsml, audioBsml, moduleBsml, flow, chat, song, plugin, config, audioRuntime, registry, deviceFeed, chatModule, bsrModule, audioModule, coreProject, chatProject, bsrProject, audioProject, questMenu, questBsr, quest1453Menu, quest1453Bsr] =
  await Promise.all([
    read("mods/pcvr/pairing.bsml"),
    read("mods/pcvr/chatsettings.bsml"),
    read("mods/pcvr/bsrsettings.bsml"),
    read("mods/pcvr/audioSettings.bsml"),
    read("mods/pcvr/moduleSettings.bsml"),
    read("mods/pcvr/RiftPulseFlowCoordinator.cs"),
    read("mods/pcvr/RiftPulseChatPanel.cs"),
    read("mods/pcvr/RiftPulseSongRequestPanel.cs"),
    read("mods/pcvr/Plugin.cs"),
    read("mods/pcvr/RiftPulsePcvrConfig.cs"),
    read("mods/pcvr/RiftPulseAudioRuntime.cs"),
    read("mods/pcvr/RiftPulseModuleRegistry.cs"),
    read("mods/pcvr/RiftPulseDeviceFeedRuntime.cs"),
    read("mods/pcvr/ChatModulePlugin.cs"),
    read("mods/pcvr/BsrModulePlugin.cs"),
    read("mods/pcvr/AudioModulePlugin.cs"),
    read("mods/pcvr/RiftPulse.Pcvr.csproj"),
    read("mods/pcvr/RiftPulse.Pcvr.Chat.csproj"),
    read("mods/pcvr/RiftPulse.Pcvr.Bsr.csproj"),
    read("mods/pcvr/RiftPulse.Pcvr.Audio.csproj"),
    read("mods/quest/src/menu-layout-port.inc"),
    read("mods/quest/src/bsr_panel.inc"),
    read("mods/quest-1.45.3/src/menu-layout-port.inc"),
    read("mods/quest-1.45.3/src/bsr_panel.inc"),
  ]);

test("PCVR dashboard uses Beat Saber UINoGlow and explicit native BSML backgrounds", async () => {
  const textureFactory = await read("mods/pcvr/RiftPulseTextureFactory.cs");
  assert.match(pairing, /<bg background="round-rect-panel" background-color="#07111DE8">/);
  assert.doesNotMatch(flow, /ApplyMainMenuBackdrop|GetMainMenuBackgroundSprite/);
  assert.doesNotMatch(flow, /GetMainMenuBackgroundSprite/);
  assert.doesNotMatch(flow, /TintDarkPanel|ApplyPanelBackgrounds|ApplyUiMaterialToSubtree\(_riftPulseRoot\)/);
  assert.match(textureFactory, /Resources\.FindObjectsOfTypeAll<Material>\(\)/);
  assert.match(textureFactory, /candidate\.name, "UINoGlow"/);
  assert.match(textureFactory, /image\.material = material/);
  assert.doesNotMatch(textureFactory, /Shader\.Find\("UI\/Default"\)|new Material\(shader\)/);
  assert.match(textureFactory, /image\.sprite = GetSolidColorSprite\(color\)/);
  assert.doesNotMatch(textureFactory, /RiftPulse Main Menu Circuit Texture/);
});test("PCVR main menu uses separate curved Device Link and module panels", () => {
  for (const id of ["riftPulseRoot", "deviceLinkColumn", "moduleHub", "moduleCards", "moduleHeader"]) {
    assert.match(pairing, new RegExp('id="' + id + '"'));
  }
  assert.doesNotMatch(pairing, /poweredByPanel|POWERED BY|INFORMATION/);
  assert.equal((pairing.match(/bg="round-rect-panel"/g) || []).length, 2);
  assert.match(flow, /SetColumnLayout\(_deviceLinkColumn/);
  assert.match(flow, /SetColumnLayout\(_moduleHub/);
  assert.ok(!flow.includes("TintDarkPanel(_deviceLinkColumn!)"));
  assert.ok(!flow.includes("TintDarkPanel(_moduleHub!)"));
  assert.match(flow, /SetTitle\("RiftPulse"\)/);
  assert.doesNotMatch(flow, /ApplyMainMenuBackdrop\(\);/);
});

test("chat settings match the dark TTS panel and expose only width, height, and text size", () => {
  assert.match(chatBsml, /<bg background="round-rect-panel" background-color="#07111DE8">/);
  assert.match(chatBsml, /<vertical id="chatSettingsRoot" bg="round-rect-panel" bg-color="#07111DE8"/);
  assert.match(chatBsml, /<scrollable-settings-container/);
  assert.equal((chatBsml.match(/id="chatSettingsRoot"/g) || []).length, 1);
  assert.equal((chatBsml.match(/<slider-setting/g) || []).length, 3);
  for (const key of ["panel-width", "panel-height", "panel-text-size"]) {
    assert.match(chatBsml, new RegExp('value="' + key + '"'));
    assert.match(flow, new RegExp('UIValue\\("' + key + '"\\)'));
  }
  assert.doesNotMatch(chatBsml, /panel-padding|on-click=|EDIT LOBBY|EDIT IN-GAME|USE DEFAULT|SMALL|NORMAL|BIG|TWITCH|TIKTOK|YOUTUBE|COLORS|PROFILE/i);
  assert.doesNotMatch(chatBsml, /panel-[xyz]|rotation-[xyz]|POSITION &amp; ROTATION/i);
});

test("BSR settings match the dark TTS panel and expose only size plus request rules", () => {
  assert.match(bsrBsml, /<bg background="round-rect-panel" background-color="#07111DE8">/);
  assert.match(bsrBsml, /<vertical id="bsrSettingsRoot" bg="round-rect-panel" bg-color="#07111DE8"/);
  assert.match(bsrBsml, /<scrollable-settings-container/);
  assert.equal((bsrBsml.match(/id="bsrSettingsRoot"/g) || []).length, 1);
  assert.match(bsrBsml, /REQUEST RULES/);
  for (const key of ["bsr-panel-width", "bsr-panel-height", "bsr-command", "bsr-cooldown", "bsr-queue-limit"]) {
    assert.match(bsrBsml, new RegExp('value="' + key + '"'));
  }
  assert.equal((bsrBsml.match(/<slider-setting/g) || []).length, 4);
  assert.equal((bsrBsml.match(/<string-setting/g) || []).length, 1);
  assert.doesNotMatch(bsrBsml, /on-click=|EDIT LOBBY|EDIT IN-GAME|USE DEFAULT|OPEN QUEUE|SAVE SETTINGS|RECENTER|PROFILE/i);
  assert.doesNotMatch(bsrBsml, /bsr-panel-[xyz]|bsr-panel-rotation-[xyz]/);
  assert.match(flow, /private void ScheduleRulesSave\(\)/);
  assert.match(flow, /SaveBsrSettings\(/);
  assert.match(flow, /SaveRulesDebouncedAsync\(generation\)/);
});

test("audio settings restore the established TTS and per-event alert controls", () => {
  assert.match(audioBsml, /<scrollable-settings-container/);
  assert.match(audioBsml, /vertical-fit="PreferredSize"/);
  assert.equal((audioBsml.match(/id="audioSettingsRoot"/g) || []).length, 1);
  assert.match(audioBsml, /TEXT TO SPEECH/);
  assert.match(audioBsml, /SOUND ALERTS/);
  assert.doesNotMatch(audioBsml, /<horizontal[^>]*>[\s\S]*?<slider-setting/);
  for (const action of ["test-follow", "test-subscription", "test-gift", "test-bits", "test-super-chat", "test-super-sticker", "test-raid", "test-like", "test-share", "test-member-join", "test-donation"]) {
    assert.match(audioBsml, new RegExp('on-click="' + action + '"'));
  }
});

test("Chat, BSR, and Audio settings use native scroll containers for overflow", () => {
  assert.match(chatBsml, /<scrollable-settings-container/);
  assert.match(bsrBsml, /<scrollable-settings-container/);
  assert.match(audioBsml, /<scrollable-settings-container/);
  assert.match(flow, /var compactSingleScreen = scroll == null/);
  assert.match(flow, /compactSingleScreen \? 5\.8f : 7\.5f/);
  assert.equal((flow.match(/RiftPulseSettingsLayout\.Apply\(_settingsRoot\)/g) || []).length, 3);
  assert.match(flow, /root\.GetComponentsInChildren<Transform>\(true\)/);
  for (const view of [chatBsml, bsrBsml, audioBsml]) {
    assert.match(view, /vertical-fit="PreferredSize"/);
    assert.match(view, /<bg background="round-rect-panel" background-color="#07111DE8">/);
  }
  for (const id of ["chatSettingsRoot", "bsrSettingsRoot", "audioSettingsRoot"]) {
    assert.match(flow, new RegExp('UIComponent\\(\"' + id + '\"\\)'));
  }
  assert.doesNotMatch(chatBsml + bsrBsml, /EDIT LOBBY|EDIT IN-GAME|LIVE CHAT  \/  DISPLAY|LIVE BSR  \/  QUEUE/);


});
test("floating and settings UI assign Beat Saber UINoGlow to custom images", async () => {
  const colorPicker = await read("mods/pcvr/RiftPulseChatColorPicker.cs");
  const textureFactory = await read("mods/pcvr/RiftPulseTextureFactory.cs");
  assert.match(textureFactory, /ApplyUiMaterial\(Image\? image\)/);
  assert.match(textureFactory, /ApplyUiMaterialToSubtree\(Transform\? root\)/);
  assert.match(textureFactory, /candidate\.name, "UINoGlow"/);
  assert.match(textureFactory, /image\.material = material/);
  assert.match(chat, /ApplyUiMaterialToSubtree\(panel\.transform\)/);
  assert.match(chat, /ApplyUiMaterial\(image\)/);
  assert.match(song, /ApplyUiMaterialToSubtree\(_panel\.transform\)/);
  assert.match(colorPicker, /ApplyUiMaterialToSubtree\(root\)/);
  assert.match(colorPicker, /ApplySolidColor\(surfaceImage, PanelColor/);
});
test("module settings expose exactly one safe on/off toggle per module", () => {
  assert.match(moduleBsml, /id="moduleSettingsRoot"/);
  assert.match(moduleBsml, /<bg background="round-rect-panel" background-color="#07111DE8">/);
  for (const id of ["chatModuleToggle", "bsrModuleToggle", "audioModuleToggle"]) assert.match(moduleBsml, new RegExp('id="' + id + '"'));
  for (const action of ["toggle-chat-module", "toggle-bsr-module", "toggle-audio-module"]) {
    assert.match(moduleBsml, new RegExp('on-click="' + action + '"'));
    assert.ok(flow.includes('[UIAction("' + action + '")]'), "Missing module UIAction: " + action);
  }
  assert.equal((moduleBsml.match(/<button\b/g) || []).length, 3);
  assert.doesNotMatch(moduleBsml, /configure-|open-bsr-queue|recenter-/);
  assert.match(flow, /public void ToggleChatPreview\(\)/);
  assert.match(flow, /public void ToggleBsrPreview\(\)/);
  assert.match(flow, /public void ToggleAudioModulePreview\(\)/);
  assert.doesNotMatch(flow, /Pair this installation using Generate Pairing Code before changing account settings/);
  assert.match(flow, /SetToggleLabel\(_chatModuleToggle/);
  assert.match(flow, /SetToggleLabel\(_bsrModuleToggle/);
  assert.match(flow, /SetToggleLabel\(_audioModuleToggle/);
});
test("website module toggles sync into the running game without reopening the mod menu", () => {
  assert.ok(plugin.includes("AddComponent<RiftPulseModuleSettingsWatcher>()"));
  assert.ok(plugin.includes("class RiftPulseModuleSettingsWatcher"));
  assert.ok(plugin.includes("ActivePairingView?.PollAccountSettingsIfDue()"));
  assert.match(plugin, /_startupPanelsOpened/);
  assert.match(plugin, /RiftPulseModuleRegistry\.Chat\.OpenPanel\(\)/);
  assert.match(plugin, /RiftPulseModuleRegistry\.Bsr\.OpenPanel\(\)/);
  assert.ok(flow.includes("internal void PollAccountSettingsIfDue()"));
  assert.ok(flow.includes("Time.realtimeSinceStartup + 3f"));
  assert.ok(flow.includes("LoadAccountModuleSettings(quiet: true)"));
});

test("audio module changes refresh immediately and the fallback poll is five seconds", () => {
  assert.ok(flow.includes("RiftPulseModuleRegistry.Audio != null) RiftPulseModuleRegistry.Audio.RefreshNow()"));
  assert.ok(audioRuntime.includes("_nextConfigRefreshAt = Time.realtimeSinceStartup + 5f;"));
});

test("PCVR lifecycle avoids redundant per-frame work and full rerenders on unchanged snapshots", () => {
  assert.match(chatModule, /private bool\? _lastEnabledState/);
  assert.match(chatModule, /if \(_lastEnabledState\.HasValue && _lastEnabledState\.Value == enabled\) return/);
  assert.match(chat, /string\.Equals\(_lastRenderedFeedJson, json, StringComparison\.Ordinal\)/);
  assert.match(chat, /Resources\.FindObjectsOfTypeAll<TMP_FontAsset>\(\)/);
  assert.match(chat, /_cachedPanelFont/);
  assert.match(song, /_pendingProfilePoseApply/);
  assert.match(song, /RelayoutPanel\(\)/);
  assert.doesNotMatch(song, /LoadPanelPose\(\);\s*DestroyPanel\(\);/);
});

test("Chat FloatingScreen keeps texture-backed custom surfaces on the texture-safe UI material", () => {
  assert.match(chat, /ApplyTexturePanelBackgrounds/);
  assert.match(chat, /RiftPulse Chat Panel Surface/);
  assert.match(chat, /RiftPulseTextureFactory\.ApplySolidColor/);
  assert.match(chat, /imageName\.StartsWith\("RiftPulse Chat"/);
  assert.match(chat, /image\.enabled = false/);
  assert.doesNotMatch(chat, /GetChatUiMaterial|GetWhiteSprite|image\.color = tint/);
  assert.doesNotMatch(chat, /_headerBackground\.color = RiftPulseChatPanelPreferences\.HighlightColor/);
});test("fresh-install BSR disables the stock white FloatingScreen background and owns its dark surface", () => {
  assert.match(song, /root\.GetComponentsInChildren<Image>\(true\)/);
  assert.match(song, /disabledStockSurfaces/);
  assert.match(song, /inheritedImage\.gameObject\.SetActive\(false\)/);
  assert.match(song, /RiftPulse-owned, fully opaque surface/);
  assert.match(song, /panelSurfaceRect\.SetAsFirstSibling\(\)/);
  assert.match(song, /new Color\(0\.018f, 0\.028f, 0\.060f, 1f\)/);
});

test("BSR surfaces and buttons keep baked RGBA textures on the texture-safe UI material", () => {
  assert.doesNotMatch(song, /_bsrUiMaterial|_solidColorSprites/);
  assert.match(song, /GetSolidColorSprite\(Color color\)[\s\S]*RiftPulseTextureFactory\.GetSolidColorSprite\(color\)/);
  assert.match(song, /GetBsrUiMaterial\(\)[\s\S]*RiftPulseTextureFactory\.GetUiMaterial\(\)/);
  assert.match(song, /panelSurfaceImage\.sprite = GetSolidColorSprite\(panelSurfaceColor\)/);
  assert.match(song, /_detailCardBackground\.sprite = GetSolidColorSprite/);
  assert.match(song, /backgroundImage\.sprite = GetSolidColorSprite/);
  assert.match(song, /viewportImage\.sprite = GetSolidColorSprite/);
  assert.match(song, /image\.sprite = GetSolidColorSprite\(tint\)/);
  assert.match(song, /image\.color = Color\.white/);
  assert.match(song, /_detailArtwork\.material = GetBsrUiMaterial\(\)/);
  assert.match(song, /ApplyUiMaterialToSubtree\(_panel\.transform\)/);
});test("BSR selected-song details are separated from action buttons and use clean labels", () => {
  assert.ok(song.includes("SELECT A REQUEST"));
  assert.ok(song.includes("_panelHeight * 0.17f"));
  assert.match(song, /BSR Selected Blue Outline/);
  assert.doesNotMatch(song, /ÃƒÂ¯Ã‚Â¿Ã‚Â½/);
});
test("BSR queue keeps detail actions closed until a viewer row is selected", () => {
  assert.match(song, /private void SetDetailPaneVisible\(bool visible\)/);
  assert.match(song, /else if \(_selectedIndex < 0 \|\| _selectedIndex >= visible.Count\)/);
  assert.match(song, /_instance\._selectedIndex = -1;/);
  assert.match(song, /_nextPollAt = Time\.realtimeSinceStartup \+ 3\.0f;/);
  assert.match(song, /JObject\.Parse\(payload\)/);
  assert.match(song, /root\["settings"\]\?\.Value<bool\?>\("queueOpen"\)/);
  assert.match(song, /ParseRequestItems\(root\["requests"\]/);
  assert.match(song, /BSR queue sync: enabled=/);
  assert.match(song, /for \(var i = start; i < end; i\+\+\)/);
  assert.match(song, /if \(!_clearConfirmation && !_blockConfirmation\)/);
  assert.match(song, /_queueScroll\.verticalNormalizedPosition = 0f/);
  assert.ok(song.indexOf("Always render the request rows first") < song.indexOf("else if (_selectedIndex < 0"));
  assert.match(song, /SetActionButtons\(false\)/);
  assert.match(song, /gameObject\.SetActive\(enabled\)/);
});

test("PCVR TTS speaks configured chat and event messages through game audio", () => {
  assert.match(audioRuntime, /QueueSpeech\(message, tts, isEvent\)/);
  assert.match(audioRuntime, /tts\.enabled/);
  assert.match(audioRuntime, /tts\.speakChat/);
  assert.match(audioRuntime, /tts\.speakEvents/);
  assert.match(audioRuntime, /PlayWave\(wave, _ttsSource/);
  assert.ok(deviceFeed.includes("FeedUrl"));
  assert.ok(deviceFeed.includes("FeedReceived?.Invoke(body)"));
  assert.ok(deviceFeed.includes('RiftPulseModuleRegistry.IsInstalled("chat")'));
  assert.ok(deviceFeed.includes('RiftPulseModuleRegistry.IsInstalled("audio")'));
  assert.ok(chat.includes("internal static void AcceptFeed(string json)"));
  assert.ok(chat.includes('!_chatEnabled || !RiftPulseModuleRegistry.IsInstalled("chat")'),
    "The optional Chat assembly must own the visual panel gate.");
  assert.ok(audioModule.includes("RiftPulseAudioRuntime.ProcessFeed(json)"),
    "Audio receives shared Core feed events without relying on Chat.");
});

test("BSR validates the extracted map on disk and polls SongCore's real load state", () => {
  const downloadMethod = song.slice(song.indexOf("private async Task DownloadAndInstall(SongRequest item)"));
  const capture = downloadMethod.indexOf("var gameDataPath = Application.dataPath;");
  const metadataAwait = downloadMethod.indexOf("await Http.GetStringAsync");
  assert.ok(capture >= 0 && metadataAwait > capture, "Unity's data path must be captured before the first await in DownloadAndInstall.");
  assert.match(song, /Path\.Combine\(gameDataPath, "CustomLevels"\)/);
  assert.match(song, /private static bool HasUsableSongFolder\(string directory\)/);
  assert.match(song, /_songFilename/);
  assert.match(song, /BSR extraction verified: folder=/);
  assert.match(song, /RiftPulse-BSR-/);
  assert.match(song, /FindSongInfoFile/);
  assert.match(song, /Info\.dat buried in a wrapper folder is not an installed map/);
  assert.match(song, /SearchOption\.TopDirectoryOnly/);
  assert.match(song, /Copy the entire map-root tree/);
  assert.match(song, /audioRelative/);
  assert.match(song, /Info\.dat references an audio file that is missing from the archive/);
  assert.match(song, /RefreshSongCoreAndWait\(mapHash\)/);
  assert.match(song, /AreSongsLoaded/);
  assert.match(song, /AreSongsLoading/);
  assert.match(song, /maxAttempts = 360/);
  assert.match(song, /completedScanWithoutMap/);
  assert.match(song, /GetLevelByHash/);
  assert.match(song, /private static void BeginAutoOpenDownloadedSong/);
  assert.match(song, /Run the post-install handoff from Unity's main thread/);
  assert.match(song, /EnsureSessionPlaylist\(\)/);
  assert.match(song, /PlaylistManager is unavailable/);
  assert.match(song, /Created session playlist/);
  assert.match(song, /Added downloaded song to session playlist/);
  assert.match(song, /RiftPulse Requests/);
  assert.match(song, /Enum\.Parse\(categoryType, "CustomSongs"\)/);
  assert.match(song, /GetBeatmapKeys/);
  assert.match(song, /State\(CustomSongs, BeatmapLevelPack, BeatmapKey, BeatmapLevel\)/);
  assert.match(song, /PresentFlowCoordinatorOrAskForTutorial/);
  assert.match(song, /SelectLevel/);
  assert.match(song, /Song preview opened/);
  assert.doesNotMatch(song, /ResetAllFilterSettings|SearchTextInputFieldViewOnValueChanged|HandleLevelSearchViewControllerDidPressSearchButton/);
  assert.match(song, /TryOpenPendingDownloadedSong\(\);/);
  assert.match(song, /private static bool MainThread\(Action action\)/);
  assert.doesNotMatch(song, /SongsLoadedEvent/);
  assert.doesNotMatch(song, /TimeSpan\.FromSeconds\(45\)/);
});

test("completed BSR downloads are added to the current session playlist and open their preview", () => {
  const begin = song.indexOf("private static void BeginAutoOpenDownloadedSong");
  const lateUpdate = song.indexOf("private void LateUpdate()");
  assert.ok(begin >= 0 && lateUpdate > begin);
  assert.match(song, /_pendingSongAutoOpen = true;/);
  assert.match(song, /_pendingSongFlowPresented = false;/);
  assert.match(song, /_pendingSongAddedToPlaylist = false;/);
  assert.match(song, /MainThread\(\(\) => BeginAutoOpenDownloadedSong\(item, mapHash\)\)/);
  assert.match(song, /Created session playlist/);
  assert.match(song, /AddDownloadedSongToSessionPlaylist/);
  assert.match(song, /StoreAndRefreshSessionPlaylist/);
  assert.match(song, /PlaylistLevelPack/);
  assert.match(song, /Song preview opened/);
  assert.match(song, /songs\.Insert\(0, addedEntry\)/);
  assert.match(song, /Move the requested entry to index zero/);
  assert.match(song, /Avoid PlaylistChanged/);
  assert.match(song, /RequestRefresh/);
  assert.doesNotMatch(song, /IsPlaylistMenuReadyForChangeNotification|raiseChanged\.Invoke|_pendingSongPlaylistChangedRaised/);
  const handoffStart = song.indexOf("private void TryOpenPendingDownloadedSong");
  const handoffEnd = song.indexOf("private void SetAutoOpenStatus", handoffStart);
  const handoff = song.slice(handoffStart, handoffEnd);
  const addToPlaylist = handoff.indexOf("AddDownloadedSongToSessionPlaylist(hash, _pendingSongName, level)");
  const gameplayDeferral = handoff.indexOf('var sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name');
  const openSolo = handoff.indexOf("PresentFlowCoordinatorOrAskForTutorial");
  const selectLevel = handoff.indexOf("selectLevel.Invoke(collectionNavigation, new[] { level })");
  assert.ok(addToPlaylist >= 0 && gameplayDeferral > addToPlaylist, "persist the request before deferring menu navigation during gameplay");
  assert.ok(openSolo >= 0 && selectLevel > openSolo, "present the Solo playlist and select the requested map without invoking the fragile per-playlist event");
  assert.match(song, /TryOpenPendingDownloadedSong\(\);/);
  assert.match(song.slice(lateUpdate), /if \(_sessionPlaylist == null\) EnsureSessionPlaylist\(\)/);
  assert.match(song.slice(lateUpdate), /TryOpenPendingDownloadedSong\(\);/);
});

test("BSR startup replaces only RiftPulse session playlists and preserves downloaded CustomLevels", () => {
  assert.match(song, /private static bool _sessionPlaylistCleanupComplete/);
  assert.match(song, /RemovePreviousSessionPlaylists\(manager\)/);
  assert.match(song, /GetAllPlaylists/);
  assert.match(song, /StartsWith\("RiftPulse-Session-"/);
  assert.match(song, /string\.Equals\(author, "RiftPulse", StringComparison\.OrdinalIgnoreCase\)/);
  assert.match(song, /Songs requested during this Beat Saber session\. Created by RiftPulse\./);
  assert.match(song, /deletePlaylist\.Invoke\(manager, new\[\] \{ playlist \}\)/);
  assert.match(song, /RiftPulse startup session reset/);
  const cleanupStart = song.indexOf("private static void RemovePreviousSessionPlaylists");
  const cleanupEnd = song.indexOf("private static object? EnsureSessionPlaylist", cleanupStart);
  const cleanup = song.slice(cleanupStart, cleanupEnd);
  assert.ok(cleanupStart >= 0 && cleanupEnd > cleanupStart);
  assert.doesNotMatch(cleanup, /Directory\.Delete|Directory\.Move/);
  assert.match(song, /Path\.Combine\(gameDataPath, "CustomLevels"\)/);
});

test("PCVR BSR uses full-width queue rows and renders every BeatSaver difficulty", () => {
  assert.match(song, /_panelWidth \* 0\.94f/);
  assert.match(song, /GetDifficultyRowHeight/);
  assert.match(song, /Keep every difficulty/);
  assert.match(song, /OrderBy\(value => value\.Rank\)/);
  assert.doesNotMatch(song, /\.Take\(2\)/);
  assert.match(song, /BSR Song Difficulties/);
  assert.match(song, /BSR Selected Blue Outline/);
  assert.match(song, /_queueScroll\.vertical = true/);
  assert.match(song, /YES/);
  assert.match(song, /NO/);
});
test("audio event settings can render before event defaults are loaded", async () => {
  assert.match((await read("mods/pcvr/RiftPulseAudioRuntime.cs")), /if \(events == null\) return null;/);
});
test("PCVR chat config follows the RiftPulse JSON schema and retains separate BSR state", () => {
  assert.match(config, /public int version = 8/);
  for (const key of ["bsrLobby", "bsrInGame", "bsr", "modules"]) {
    assert.match(config, new RegExp("public RiftPulse.* " + key + " ="));
  }
  for (const key of ["Enabled", "ChatSize", "ReverseChatOrder", "PlatformOriginColor", "FontSize", "AlignWithFloor",
    "ShowLockIcon", "FollowEnvironementRotation", "ShowViewerCount", "ShowFollowEvents",
    "ShowSubscriptionEvents", "ShowBitsCheeringEvents", "ShowChannelPointsEvent",
    "FilterViewersCommands", "FilterBroadcasterCommands", "BackgroundColor", "HighlightColor",
    "TextColor", "PingColor", "MenuChatPosition", "MenuChatRotation", "PlayingChatPosition",
    "PlayingChatRotation", "ModerationKeys"]) {
    assert.match(config, new RegExp("public (?:bool|float|Vector2|Vector3|Color|List<string>) " + key + "[ ;=]"));
  }
  assert.match(config, /JsonConvert\.SerializeObject\(_data, ConfigJsonSettings\)/);
  assert.match(config, /JsonConvert\.DeserializeObject<RiftPulsePcvrConfigData>\(rawConfig, ConfigJsonSettings\)/);
  assert.match(config, /RiftPulseUnityValueConverter/);
  assert.match(config, /objectType == typeof\(Color\) \|\| objectType == typeof\(Vector2\) \|\| objectType == typeof\(Vector3\) \|\| objectType == typeof\(Quaternion\)/);
  assert.match(config, /MigrateLegacyChatSchema\(\)/);
  assert.match(config, /ObjectCreationHandling = ObjectCreationHandling.Replace/);
  assert.match(config, /seenModerationKeys/);
  assert.match(config, /File.Replace\(temp, path, null\)/);
  assert.match(config, /internal static void SaveChatState/);
  assert.match(config, /internal static RiftPulseBsrSettings GetBsrSettings/);
  assert.match(config, /internal static void SaveBsrSettings/);
  assert.match(config, /requesterCooldownSeconds/);
  assert.match(config, /queueLimit/);
  assert.match(config, /ClampFinite\(width, 60f, 240f, 120f\)/);
  assert.match(config, /NormalizeVector3/);
  assert.match(config, /NormalizeQuaternion/);
  assert.match(config, /NormalizePanel/);
  assert.doesNotMatch(config, /chat\.FontSize = chat\.LegacyTextSize/);
  assert.match(config, /chat\.ChatSize = new Vector2\(_data\.chatLobby\.width, _data\.chatLobby\.height\)/);
  assert.doesNotMatch(config, /chat\.ChatSize = new Vector2\(_data\.chatInGame\.width/);
  assert.match(config, /CleanupMigratedFiles\(\)/);
  assert.match(config, /credential deliberately remain separate/);
  assert.match(chat, /SaveChatState/);
  assert.match(chat, /SavePlacementProfile\(\)/);
  assert.match(chat, /SaveRotationOffset\(/);
  assert.match(chat, /SyncPositionFromWorld\(/);
  assert.match(chat, /RiftPulsePairingViewController\.BsrCommand/);
  assert.match(chat, /StringComparison\.OrdinalIgnoreCase/);
  assert.match(song, /SaveBsrPlacement/);
  assert.match(flow, /SaveModules/);
  // Core orchestrates through the optional module contracts; implementation ownership stays in the DLLs.
  assert.match(flow, /RiftPulseModuleRegistry\.Chat/);
  assert.match(flow, /RiftPulseModuleRegistry\.Bsr/);
  assert.match(chatModule, /RiftPulseChatPanelPreferences\.ApplyEnabledState/);
  assert.match(bsrModule, /RiftPulseSongRequestPanel\.SetModuleEnabled/);
  assert.match(chat, /if \(!_chatEnabled\)/);
  assert.match(song, /if \(!_moduleEnabled\)/);
});
test("moved panels persist in their creation XR-origin basis across scene camera replacement", () => {
  assert.match(chat, /cameraTransform\.root/);
  assert.match(chat, /HorizontalCameraRotation\(cameraTransform\)/);
  assert.match(chat, /private void OnApplicationQuit\(\)\s*\{\s*SavePlacement\(force: true\)/);
  assert.match(song, /private void OnApplicationQuit\(\)\s*\{\s*PersistDraggedPose\(force: true\);\s*SavePanelPose\(\)/);
  assert.match(song, /private Vector3 _poseAnchor/);
  assert.match(song, /private bool _poseBasisCaptured/);
  assert.match(song, /CapturePoseBasis\(camera\.transform\)/);
  assert.match(song, /var delta = position - _poseAnchor/);
  assert.match(song, /Vector3\.Dot\(delta, _poseRight\)/);
  assert.match(song, /Vector3\.Dot\(delta, _poseForward\)/);
  assert.doesNotMatch(song.slice(song.indexOf("private void PersistDraggedPose"), song.indexOf("private bool EnsurePanel")), /Camera\.main/);
  assert.match(config, /var resetBsrDefaultsForV6 = _data\.version < 6/);
  assert.match(config, /ResetBsrPlacementToDefault\(_data\.bsrLobby\)/);
  assert.match(config, /ResetBsrPlacementToDefault\(_data\.bsrInGame\)/);
  assert.match(config, /target\.hasSavedRotationOffset = !IsDefaultPose\(position, RiftPulsePcvrDefaults\.BsrPanelPosition\)/);
  assert.match(config, /Quaternion.Angle\(rotationOffset, RiftPulsePcvrDefaults\.BsrPanelRotationOffset\)/);
  assert.match(song, /_lastPersistedPosition = _panel\.ScreenPosition/);
  assert.match(song, /_lastPersistedRotation = _panel\.ScreenRotation/);
  assert.match(chat, /SavePlacementProfile\(\)/);
  assert.match(song, /SaveBsrPlacement/);
});

test("module menus allocate vertical space for wrapped labels instead of stacking them", () => {
  assert.match(flow, /internal static void FitTextHeights\(/);
  assert.match(flow, /label\.GetPreferredValues\(content, width, 1000f\)/);
  assert.match(flow, /FitTextHeights\(_deviceLinkColumn/);
  assert.match(flow, /FitTextHeights\(_moduleHub/);
  assert.match(flow, /FitTextHeights\(_settingsRoot, 3\.4f, 11f\)/);
});

test("every PCVR BSML click action and bound value is registered", () => {
  const views = [pairing, chatBsml, bsrBsml, audioBsml, moduleBsml];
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
test("fresh PCVR installs use fixed BeatSaberPlus chat and closer forward-facing BSR defaults", () => {
  assert.doesNotMatch(plugin, /RiftPulseChatPanel\.Initialize\(\)|RiftPulseSongRequestPanel\.Initialize\(\)/,
    "Core must not eagerly construct optional module drivers.");
  assert.match(chatModule, /RiftPulseModuleRegistry\.Register\(_module\)/);
  assert.match(chatModule, /public void Update\(\)[\s\S]*if \(Enabled\)[\s\S]*Initialize\(\)/);
  assert.match(chatModule, /RiftPulseChatPanel\.Initialize\(\)/);
  assert.match(bsrModule, /RiftPulseModuleRegistry\.Register\(_module\)/);
  assert.match(bsrModule, /RiftPulseSongRequestPanel\.Initialize\(\)/);
  assert.match(config, /MenuChatPosition = RiftPulsePcvrDefaults\.MenuChatPosition/);
  assert.match(config, /new Vector3\(0f, 4\.1f, 3\.5f\)/);
  assert.match(config, /new Vector3\(0f, 4\.2f, 5\.8f\)/);
  assert.match(config, /BsrPanelPosition = new Vector3\(3\.04541945f, 1\.92852068f, 0\.3f\)/);
  assert.match(config, /BsrPanelRotation = new Vector3\(0f, 180f, 0f\)/);
  assert.match(config, /BsrPanelRotationOffset/);
  assert.match(config, /new Vector3\(3\.2f, 4\.25f, 4\.4f\)/);
  assert.match(config, /new Vector3\(0f, 217f, 0f\)/);
  assert.match(config, /staleAutoPersistedDefault/);
  assert.match(song, /DefaultPanelOffset = RiftPulsePcvrDefaults\.BsrPanelPosition/);
  assert.match(song, /DefaultPanelRotation = RiftPulsePcvrDefaults\.BsrPanelRotation/);
  assert.match(song, /DefaultPanelRotationOffset = RiftPulsePcvrDefaults\.BsrPanelRotationOffset/);
  assert.match(chat, /private bool _chatEnabled = true;/);
  assert.match(song, /private bool _moduleEnabled = true;/);
  assert.match(config, /legacyDefault/);
  assert.match(config, /ReadValues\(fileName\)/);
  assert.match(config, /text\.Split\(new\[\]/);
  assert.match(config, /if \(values\.Length < 7 && !gameplay\)/);
  assert.match(config, /if \(!_data\.bsrInGame\.initialized && _data\.bsrLobby\.initialized\)/);
  assert.match(config, /_data\.bsrInGame\.position = _data\.bsrLobby\.position/);
  assert.match(config, /RiftPulsePcvrDefaults\.BsrPanelPosition/);
  assert.match(config, /RiftPulsePcvrDefaults\.BsrPanelRotation/);
  assert.match(chat, /private static readonly Vector3 MenuDefaultPosition = new Vector3\(0f, 4\.1f, 3\.5f\)/);
  assert.match(chat, /private static readonly Vector3 GameplayDefaultPosition = new Vector3\(0f, 4\.2f, 5\.8f\)/);
});

test("both floating panels wait for the XR tracking origin to settle before first placement", () => {
  assert.match(config, /class RiftPulsePcvrPlacementReadiness/);
  assert.match(config, /RequiredStableSeconds = 1\.0f/);
  assert.match(chat, /RiftPulsePcvrPlacementReadiness\.TryGetReadyCamera\(out var camera\)/);
  assert.match(song, /RiftPulsePcvrPlacementReadiness\.TryGetReadyCamera\(out var camera\)/);
});

test("PCVR creates a branded per-session playlist and selects the downloaded map in its native preview", async () => {
  const project = await read("mods/pcvr/RiftPulse.Pcvr.Bsr.csproj");
  assert.match(song, /GetDefaultPlaylistManager/);
  assert.match(song, /CreatePlaylist/);
  assert.match(song, /SetCover/);
  assert.match(song, /RiftPulse\.Pcvr\.Bsr\.RiftPulsePlaylistCover\.png/);
  assert.match(song, /StoreAndRefreshSessionPlaylist/);
  assert.match(song, /playlist\.Add|add\.Invoke\(playlist/);
  assert.match(song, /parameters\[0\]\.ParameterType == nullableCategoryType/);
  assert.match(song, /parameters\[1\]\.ParameterType\.IsInstanceOfType\(playlistPack\)/);
  assert.match(song, /parameters\[2\]\.ParameterType\.IsByRef/);
  assert.match(song, /SelectLevel/);
  assert.match(song, /coverRect\.anchorMin = coverRect\.anchorMax = new Vector2\(0\.5f, 0\.5f\)/);
  assert.match(song, /BeatSaver cover decoded for/);
  assert.match(project, /EmbeddedResource Include="RiftPulsePlaylistCover\.png"/);
  assert.match(project, /LogicalName>RiftPulse\.Pcvr\.Bsr\.RiftPulsePlaylistCover\.png/);
  assert.doesNotMatch(song, /using BeatSaberPlaylistsLib/);
  assert.doesNotMatch(song, /ResetAllFilterSettings|SearchTextInputFieldViewOnValueChanged/);
});

test("plugin waits safely for BSML menu registry initialization", () => {
  assert.match(plugin, /catch \(InvalidOperationException\)/);
  assert.match(plugin, /waiting for MainMenuInitializing/);
});

test("SongCore load-state and map-hash lookup use the installed 3.15.3 API", () => {
  assert.match(song, /GetProperty\("AreSongsLoaded", flags\)\?\.GetValue\(null, null\)/);
  assert.match(song, /GetProperty\("AreSongsLoading", flags\)\?\.GetValue\(null, null\)/);
  assert.match(song, /GetMethod\("GetLevelByHash", flags, null, new\[\] \{ typeof\(string\) \}, null\)/);
  assert.match(song, /GetMethod\("RefreshSongs",\s*BindingFlags\.Public \| BindingFlags\.Instance/);
  assert.match(song, /refresh\.Invoke\(instance, new object\[\] \{ false \}\)/);
  assert.doesNotMatch(song, /SongsLoadedEvent/);
  assert.doesNotMatch(song, /GetProperty\("AreSongsLoaded", instanceFlags\)/);
});

test("PCVR BSR keeps its original colored toolbar, split panes and side-by-side actions", () => {
  assert.match(song, /"BSR Back To Queue", "BACK"/);
  assert.match(song, /"CLEAR QUEUE"/);
  assert.match(song, /"RECENT SONGS"/);
  assert.match(song, /"CLOSE QUEUE"/);
  assert.match(song, /"BLOCKLIST"/);
  assert.match(song, /"REFRESH QUEUE"/);
  assert.match(song, /RiftPulse BSR Detail Card/);
  assert.match(song, /RiftPulse BSR Queue Viewport/);
  assert.match(song, /private void CreateQueueScrollView/);
  assert.match(song, /SetDetailPaneVisible\(true\)/);
  assert.match(song, /YES  \/  DOWNLOAD/);
  assert.match(song, /NO  \/  REMOVE/);
  assert.match(song, /_detailCardBackground\.material = GetBsrUiMaterial\(\)/);
  assert.match(song, /panelSurfaceColor = new Color\(0\.008f, 0\.012f, 0\.028f, 1f\)/);
  assert.match(song, /background\.sprite = GetSolidColorSprite/);
  assert.match(song, /https:\/\/cdn\.beatsaver\.com\//);
});test("PCVR is built as Core plus three independent optional module assemblies", () => {
  assert.match(registry, /interface IRiftPulseChatModule/);
  assert.match(registry, /interface IRiftPulseBsrModule/);
  assert.match(registry, /interface IRiftPulseAudioModule/);
  assert.match(registry, /ModulesChanged/);
  assert.ok(!coreProject.includes('Compile Include="RiftPulseChatPanel.cs"'));
  assert.ok(!coreProject.includes('Compile Include="RiftPulseSongRequestPanel.cs"'));
  assert.ok(!coreProject.includes('Compile Include="RiftPulseAudioRuntime.cs"'));
  assert.ok(chatProject.includes('Compile Include="RiftPulseChatPanel.cs"'));
  assert.ok(bsrProject.includes('Compile Include="RiftPulseSongRequestPanel.cs"'));
  assert.ok(audioProject.includes('Compile Include="RiftPulseAudioRuntime.cs"'));
  for (const project of [chatProject, bsrProject, audioProject]) {
    assert.ok(project.includes('ProjectReference Include="RiftPulse.Pcvr.csproj"'));
  }
});
test("PCVR dashboard preserves the original wide device rail and module hub", () => {
  assert.match(pairing, /YOUR STREAM\. THREE CONTROL CARDS\./);
  for (const label of [
    "01  /  LIVE CHAT", "02  /  SONG REQUESTS", "03  /  AUDIO &amp; EVENTS",
    "DISPLAY  /  COLORS  /  FILTERS", "COMMAND  /  QUEUE  /  DOWNLOADS",
    "TEXT-TO-SPEECH  /  SOUND ALERTS"
  ]) assert.ok(pairing.includes(label), "Missing PCVR reference label: " + label);
  assert.match(flow, /SetColumnLayout\(_deviceLinkColumn, 27f, 24f, 0\.9f\)/);
  assert.match(flow, /SetColumnLayout\(_moduleHub, 86f, 80f, 2\.0f\)/);
  assert.match(flow, /cardLayout\.minWidth = 24f/);
  assert.match(flow, /cardLayout\.preferredWidth = 27f/);
  assert.doesNotMatch(pairing, /chatCardStatusText|bsrCardStatusText|audioCardStatusText/);
});
test("Quest 1.40.8 and 1.45.3 main menus match the PCVR three-card reference", () => {
  for (const [label, menu] of [["Quest 1.40.8", questMenu], ["Quest 1.45.3", quest1453Menu]]) {
    assert.match(menu, /RiftPulse PCVR Reference Main Menu/);
    assert.match(menu, /"RiftPulse Device Link", 27\.0f, 60\.0f/);
    assert.match(menu, /"RiftPulse Module Hub", 86\.0f, 60\.0f/);
    assert.match(menu, /YOUR STREAM\. THREE CONTROL CARDS\./);
    assert.match(menu, /01  \/  LIVE CHAT/);
    assert.match(menu, /02  \/  SONG REQUESTS/);
    assert.match(menu, /03  \/  AUDIO & EVENTS/);
    assert.match(menu, /DISPLAY  \/  COLORS  \/  FILTERS/);
    assert.match(menu, /COMMAND  \/  QUEUE  \/  DOWNLOADS/);
    assert.match(menu, /TEXT-TO-SPEECH  \/  SOUND ALERTS/);
    assert.match(menu, /cardName, 24\.5f, 34\.0f, 2\.0f/);
    assert.match(menu, /"CONFIGURE", 20\.5f, 5\.5f/);
    assert.match(menu, /Color\(0\.008f, 0\.018f, 0\.036f, 0\.94f\)/);
    assert.match(menu, /Color\(0\.94f, 0\.30f, 0\.36f, 0\.98f\)/);
    assert.match(menu, /Color\(0\.02f, 0\.60f, 0\.92f, 0\.98f\)/);
  }
});

test("Quest 1.40.8 and 1.45.3 BSR use full-width cards with every difficulty", () => {
  for (const [label, bsr] of [["Quest 1.40.8", questBsr], ["Quest 1.45.3", quest1453Bsr]]) {
    assert.match(bsr, /float width = 180\.0f/);
    assert.match(bsr, /float height = 112\.0f/);
    assert.match(bsr, /worldBsrPose\.width \/ 180\.0f/);
    assert.match(bsr, /worldBsrPose\.height \/ 112\.0f/);
    assert.match(bsr, /const size_t count = metadata->difficulties\.size\(\);/);
    assert.match(bsr, /BsrDifficultyRowHeight/);
    assert.match(bsr, /worldBsrPose\.width \* 0\.94f, rowHeight/);
    assert.match(bsr, /rowLayout->set_preferredWidth\(worldBsrPose\.width \* 0\.94f\)/);
    assert.match(bsr, /rowLayout->set_preferredHeight\(rowHeight\)/);
    assert.match(bsr, /worldBsrPose\.width \* 0\.27f, rowHeight - 2\.0f/);
    assert.match(bsr, /worldBsrPose\.height \* 0\.53f/);
    assert.match(bsr, /SetAsLastSibling/);
    assert.match(bsr, /"CLEAR QUEUE"/);
    assert.match(bsr, /"RECENT SONGS"/);
    assert.match(bsr, /"CLOSE QUEUE"/);
    assert.match(bsr, /"BLOCKLIST"/);
    assert.ok(bsr.includes('"YES  /  DOWNLOAD"'));
    assert.ok(bsr.includes('"NO  /  REMOVE"'));
    assert.match(bsr, /worldBsrQueueContent/);
    assert.match(bsr, /worldBsrQueueScroll/);
    assert.match(bsr, /set_vertical\(true\)/);
    assert.match(bsr, /worldBsrPose\.width = 180\.0f/);
    assert.match(bsr, /worldBsrPose\.height = 112\.0f/);
  }
});
test("PCVR device chat feed starts without opening the RiftPulse menu and retries safely", () => {
  assert.doesNotMatch(deviceFeed, /RiftPulseFlowCoordinator\.IsDevicePaired/);
  assert.match(deviceFeed, /RiftPulsePairingViewController\.DeviceCredential/);
  assert.match(deviceFeed, /HasStoredDeviceCredential/);
  assert.match(deviceFeed, /private static volatile bool _requestInFlight/);
  assert.match(deviceFeed, /retrying in 30 seconds/);
  assert.ok(chat.includes("JObject.Parse(json)"));
  assert.ok(chat.includes("messageArray.OfType<JObject>()"));
  assert.ok(chat.includes("token.Value<string>(\"senderName\")"));
  assert.ok(chat.includes("token.Value<string>(\"text\")"));
  assert.match(chat, /private string _lastRenderedFeedJson/);
  assert.match(chat, /string\.Equals\(_lastRenderedFeedJson, json/);
  assert.match(chat, /_lastRenderedFeedJson = json/);
});
test("PCVR stock FloatingScreen backgrounds never deactivate the panel root", () => {
  assert.match(chat, /if \(image\.transform !==? panel\.transform\)/);
  assert.match(song, /if \(inheritedImage\.transform !==? root\)/);
});

test("PCVR chat waits for BSML dependency injection before constructing its floating screen", () => {
  assert.match(config, /GetField\("diContainer", BindingFlags\.NonPublic \| BindingFlags\.Static\)/);
  assert.match(config, /ContainerField\.GetValue\(null\)/);
  assert.match(chat, /if \(!RiftPulseBsmlReadiness\.IsReady\) return false;/);
  assert.match(chat, /if \(now < _nextPanelCreateAttemptAt\) return;/);
  assert.match(chat, /Chat panel is waiting for Beat Saber\/BSML dependency injection to finish/);
  assert.match(chat, /RenderFeed\(_lastFeedJson, force: true\)/);
  assert.match(plugin, /if \(!RiftPulseBsmlReadiness\.IsReady\) return;/);
  assert.match(plugin, /RiftPulsePcvrPlacementReadiness\.TryGetReadyCamera\(out _\)/);
});
test("BSR queue song cards display BeatSaver artwork, !bsr command, difficulty and NPS on all targets", () => {
  assert.match(song, /CreateSongCard/);
  assert.match(song, /!bsr /);
  assert.match(song, /EnsureMapMetadata/);
  assert.match(song, /Value<double\?>\("nps"\)/);
  assert.match(song, /B34DFF/);
  assert.match(song, /FF8738/);
  assert.ok(song.includes('string.Join("\\n", metadata.Difficulties'));
  assert.match(song, /OrderBy\(value => value\.Rank\)/);
  assert.doesNotMatch(song, /\.Take\(2\)/);
  assert.match(song, /GetDifficultyRowHeight/);
  assert.match(song, /_panelWidth \* 0\.94f/);
  assert.match(song, /Keep every difficulty/);
  assert.match(song, /_mapMetadataLoading.Count >= 4/);
  assert.match(song, /coverURL/);
  assert.match(song, /cfcdn\.beatsaver\.com/);
  assert.match(song, /RiftPulseTextureFactory\.ApplyUiMaterial\(coverImage\)/);
  assert.match(song, /coverImage\.SetAllDirty\(\)/);
  for (const [label, bsr] of [["Quest 1.40.8", questBsr], ["Quest 1.45.3", quest1453Bsr]]) {
    assert.match(bsr, /CreateBsrPanelButton\(worldBsrQueueContent, ""/);
    assert.match(bsr, /!bsr /);
    assert.match(bsr, /BsrDifficultyMarkup/);
    assert.match(bsr, /"nps"/);
    assert.match(bsr, /"difficulty"/);
    assert.match(bsr, /B34DFF/);
    assert.match(bsr, /FF8738/);
    assert.match(bsr, /PollBsrMapMetadataQueue/);
    assert.match(bsr, /safeCoverUrl/);
    assert.match(bsr, /result\.coverUrl = coverUrl/);
    assert.match(bsr, /StringW\(metadata->coverUrl\)/);
    assert.match(bsr, /const size_t count = metadata->difficulties\.size\(\);/);
    assert.match(bsr, /for \(size_t shown = count; shown > 0; --shown\)/);
    assert.match(bsr, /metadata->difficulties\[shown - 1\]/);
    assert.match(bsr, /diff\.nps \+ " NPS\\n"/);
    assert.ok(bsr.includes("return a.rank > b.rank"));
    assert.doesNotMatch(bsr, /hasStandard/);
    assert.doesNotMatch(bsr, /item.characteristic != "Standard"/);
    assert.match(bsr, /diff.characteristic != "Standard"/);
    assert.match(bsr, /RiftPulse BSR Selected Blue Outline/);
    assert.match(bsr, /RiftPulse BSR Selected Inner Surface/);
    assert.match(bsr, /UnityEngine::Color\(0\.12f, 0\.43f, 1\.0f, 1\.0f\)/);
    assert.match(bsr, /CreateBsrRowArtwork/);
    assert.match(bsr, /PollBsrRowArtworkRequests/);
    assert.match(bsr, /worldBsrPendingRowArtwork.size\(\) >= 2/);
    assert.match(bsr, /GetComponentInChildren<HMUI::ImageView\*>/);
    assert.match(bsr, /GetComponentInChildren<UnityEngine::UI::Image\*>/);
    assert.match(bsr, /worldBsrPose\.height \* 0\.155f/);
  }
});
test("Quest BSR artwork resolves validated BeatSaver cover URLs and bounds cached textures", () => {
  for (const bsr of [questBsr, quest1453Bsr]) {
    assert.match(bsr, /safeCoverUrl/);
    assert.match(bsr, /safeMapHash/);
    assert.match(bsr, /metadata->coverUrl/);
    assert.match(bsr, /worldBsrCachedRowArtwork\.size\(\) >= 8/);
  }
});

test("Quest optional module loaders match the Core handshake for each standalone release", async () => {
  for (const variant of ["quest", "quest-1.45.3"]) {
    const version = "0.7.9";
    const buildCode = 700009;
    for (const module of ["chat", "bsr", "audio"]) {
      const source = await read("mods/" + variant + "/modules/" + module + "_module.cpp");
      assert.ok(source.includes('CModInfo coreInfo{"riftpulse", "' + version + '", 0};'));
      assert.ok(source.includes('CModInfo{"riftpulse-' + module + '", "' + version + '", ' + buildCode + '}'));
    }
  }
});
