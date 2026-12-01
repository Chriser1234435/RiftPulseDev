import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const [main, bsr, audio] = await Promise.all([
  readFile(resolve(root, "mods/quest-1.45.3/src/main.cpp"), "utf8"),
  readFile(resolve(root, "mods/quest-1.45.3/src/bsr_panel.inc"), "utf8"),
  readFile(resolve(root, "mods/quest-1.45.3/src/audio-runtime.inc"), "utf8"),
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
    extractBlock(main, "static void ShowModuleSettingsModal() {"),
    extractBlock(audio, "static void ShowAudioSettingsModal() {"),
    extractBlock(main, "static void ShowBsrSettingsModal() {"),
  ];
  for (const callback of callbacks) {
    assert.doesNotMatch(callback, /AutoRegister|AddComponent|EnsureBsrPanelDriver|EnsureWorldChatDriver|StartQuestMenuRuntime/);
  }

  const startup = extractBlock(main, "MOD_EXTERN_FUNC void late_load() noexcept {");
  assert.match(startup, /EnsureQuestCustomTypesRegistered\(\)/);
  assert.match(startup, /EnsureBsrPanelDriver\(\)/);
  assert.doesNotMatch(startup, /EnsureWorldChatDriver/);
  assert.match(bsr, /UpdateWorldChatRuntime\(\);/);
});