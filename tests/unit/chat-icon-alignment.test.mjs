import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
const [pcvr, quest1408, quest1453] = await Promise.all([
  readFile(resolve(root, "mods/pcvr/RiftPulseChatPanel.cs"), "utf8"),
  readFile(resolve(root, "mods/quest/src/main.cpp"), "utf8"),
  readFile(resolve(root, "mods/quest-1.45.3/src/main.cpp"), "utf8"),
]);

test("PCVR and both Quest chat feeds align provider logos using measured TMP line geometry", () => {
  assert.match(pcvr, /_text\.ForceMeshUpdate\(true,\s*false\)/);
  assert.match(pcvr, /textInfo\.characterInfo\[characterIndex\]/);
  assert.match(pcvr, /character\.lineNumber/);
  assert.match(pcvr, /line\.ascender\s*\+\s*line\.descender/);
  assert.match(pcvr, /messageIconRows\.Add\(Tuple\.Create\(entry\.Item2,\s*start,\s*sourceCharacterOffset\)\)/);

  for (const source of [quest1408, quest1453]) {
    assert.match(source, /worldChatText->ForceMeshUpdate\(true,\s*false\)/);
    assert.match(source, /worldChatText->get_textInfo\(\)/);
    assert.match(source, /textInfo->characterInfo\[characterIndex\]/);
    assert.match(source, /character\.lineNumber/);
    assert.match(source, /line\.ascender\s*\+\s*line\.descender/);
    assert.match(source, /WorldChatUtf16Length\(entry\.text\)/);
    assert.match(source, /CreateWorldChatMessageProviderIcon\(root,\s*range\.provider,\s*iconCenterY\)/);
  }

  assert.doesNotMatch(pcvr, /bottomY\s*\+\s*\(linesBelow/);
  for (const source of [quest1408, quest1453]) {
    assert.doesNotMatch(source, /iconY\s*=\s*bottomY\s*\+/);
  }
});