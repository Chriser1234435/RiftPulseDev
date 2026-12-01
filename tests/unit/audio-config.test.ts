import assert from "node:assert/strict";
import test from "node:test";
import {
  AUDIO_LIMITS, AUDIO_EVENT_KINDS, DEFAULT_AUDIO_CONFIG,
  applyAudioTierLimits, applyAudioTtsPassLimits, inspectWav, resolveAudioProfile, sanitizeAudioConfig,
} from "../../packages/shared/src/audio-config.ts";

function makeWav(durationMs = 1000, channels = 1, sampleRate = 24000, bits = 16, format = 1): Uint8Array {
  const bytesPerSample = bits / 8;
  const dataBytes = Math.floor(sampleRate * durationMs / 1000) * channels * bytesPerSample;
  const bytes = new Uint8Array(44 + dataBytes);
  const view = new DataView(bytes.buffer);
  const ascii = (offset: number, value: string) => {
    for (let i = 0; i < value.length; i++) bytes[offset + i] = value.charCodeAt(i);
  };
  ascii(0, "RIFF"); view.setUint32(4, bytes.length - 8, true); ascii(8, "WAVE");
  ascii(12, "fmt "); view.setUint32(16, 16, true); view.setUint16(20, format, true);
  view.setUint16(22, channels, true); view.setUint32(24, sampleRate, true);
  view.setUint32(28, sampleRate * channels * bytesPerSample, true);
  view.setUint16(32, channels * bytesPerSample, true); view.setUint16(34, bits, true);
  ascii(36, "data"); view.setUint32(40, dataBytes, true);
  return bytes;
}

test("audio defaults include all supported provider event kinds", () => {
  assert.equal(DEFAULT_AUDIO_CONFIG.defaults.tts.enabled, false);
  for (const kind of AUDIO_EVENT_KINDS)
    assert.ok(Object.prototype.hasOwnProperty.call(DEFAULT_AUDIO_CONFIG.defaults.soundAlerts.events, kind));
});

test("partial provider overrides inherit updated shared defaults", () => {
  const sanitized = sanitizeAudioConfig({
    version: 1,
    defaults: { tts: { enabled: true, voice: "shared-voice", volume: 0.72 } },
    platformOverrides: { twitch: { tts: { enabled: false } } },
  });
  assert.ok(sanitized);
  const twitch = resolveAudioProfile(sanitized, "twitch");
  const youtube = resolveAudioProfile(sanitized, "youtube");
  assert.equal(twitch.tts.enabled, false);
  assert.equal(twitch.tts.voice, "shared-voice");
  assert.equal(twitch.tts.volume, 0.72);
  assert.equal(youtube.tts.enabled, true);
  assert.equal(youtube.tts.voice, "shared-voice");
  assert.equal(youtube.tts.volume, 0.72);
});

test("sound overrides replace only the selected platform event mapping", () => {
  const assetId = "12345678-1234-1234-1234-123456789abc";
  const sanitized = sanitizeAudioConfig({
    version: 1,
    defaults: { soundAlerts: { enabled: true, events: { follow: { assetId, volume: 0.7 } } } },
    platformOverrides: { tiktok: { soundAlerts: { events: { follow: { enabled: false } } } } },
  });
  assert.ok(sanitized);
  const tiktok = resolveAudioProfile(sanitized, "tiktok");
  const twitch = resolveAudioProfile(sanitized, "twitch");
  assert.equal(tiktok.soundAlerts.events.follow.enabled, false);
  assert.equal(tiktok.soundAlerts.events.follow.assetId, assetId);
  assert.equal(tiktok.soundAlerts.events.follow.volume, 0.7);
  assert.equal(twitch.soundAlerts.events.follow.enabled, true);
});

test("audio config rejects unknown providers and clamps unsafe speech values", () => {
  const sanitized = sanitizeAudioConfig({
    version: 1,
    defaults: { tts: { rate: 20, pitch: -5, volume: 3, maxChars: 5000, blockedWords: ["bad", "BAD", "x"] } },
    platformOverrides: { kick: { tts: { enabled: true } } },
  });
  assert.ok(sanitized);
  assert.equal(sanitized.defaults.tts.rate, 2);
  assert.equal(sanitized.defaults.tts.pitch, 0.5);
  assert.equal(sanitized.defaults.tts.volume, 1);
  assert.equal(sanitized.defaults.tts.maxChars, 240);
  assert.deepEqual(sanitized.defaults.tts.blockedWords, ["bad", "bad", "x"]);
  assert.deepEqual(sanitized.platformOverrides, {});
});

test("WAV validator accepts bounded PCM 16-bit mono/stereo files", () => {
  const mono = inspectWav(makeWav(1200), 8000);
  const stereo = inspectWav(makeWav(800, 2), 8000);
  assert.equal(mono?.durationMs, 1200);
  assert.equal(mono?.channels, 1);
  assert.equal(stereo?.channels, 2);
  assert.equal(inspectWav(makeWav(9000), 8000), null);
  assert.equal(inspectWav(makeWav(100, 1, 24000, 8), 8000), null);
  assert.equal(inspectWav(makeWav(100, 1, 24000, 16, 3), 8000), null);
});

test("Free plan keeps TTS settings configurable while enforcing server-side limits", () => {
  const config = sanitizeAudioConfig({
    version: 1,
    defaults: {
      tts: { enabled: true, voice: "custom", rate: 2, pitch: 2, maxChars: 240, cooldownMs: 500, blockedWords: Array(20).fill("blocked") },
      soundAlerts: { events: Object.fromEntries(AUDIO_EVENT_KINDS.map((kind) => [kind, { enabled: true, assetId: "12345678-1234-1234-1234-123456789abc" }])) },
    },
    platformOverrides: { twitch: { tts: { enabled: false } } },
  });
  assert.ok(config);
  const limited = applyAudioTierLimits(config, "free");
  assert.equal(limited.defaults.tts.voice, "custom");
  assert.equal(limited.defaults.tts.maxChars, 120);
  assert.equal(limited.defaults.tts.cooldownMs, 2500);
  assert.equal(limited.defaults.tts.rate, 1.25);
  assert.equal(limited.defaults.tts.blockedWords.length, 10);
  assert.equal(Object.keys(limited.platformOverrides).length, 0);
  assert.equal(AUDIO_EVENT_KINDS.filter(kind => limited.defaults.soundAlerts.events[kind].assetId).length, 3);
});

test("Premium plan permits all event mappings and provider-specific profiles", () => {
  const config = sanitizeAudioConfig({
    version: 1,
    defaults: {
      tts: { enabled: true, voice: "custom", rate: 2, pitch: 0.5, maxChars: 240, cooldownMs: 500 },
      soundAlerts: { events: Object.fromEntries(AUDIO_EVENT_KINDS.map((kind) => [kind, { enabled: true, assetId: "12345678-1234-1234-1234-123456789abc" }])) },
    },
    platformOverrides: { twitch: { tts: { voice: "Twitch voice" } } },
  });
  assert.ok(config);
  const limited = applyAudioTierLimits(config, "premium");
  assert.equal(limited.defaults.tts.maxChars, 240);
  assert.equal(limited.defaults.tts.cooldownMs, 500);
  assert.equal(AUDIO_EVENT_KINDS.filter(kind => limited.defaults.soundAlerts.events[kind].assetId).length, AUDIO_EVENT_KINDS.length);
  assert.ok(limited.platformOverrides.twitch);
  assert.equal(limited.platformOverrides.twitch?.tts?.voice, "Twitch voice");
});
test("Free and Premium upload/storage limits remain bounded", () => {
  assert.equal(AUDIO_LIMITS.free.maxAssets, 5);
  assert.equal(AUDIO_LIMITS.free.maxFileBytes, 3 * 1024 * 1024);
  assert.equal(AUDIO_LIMITS.free.maxStorageBytes, 20 * 1024 * 1024);
  assert.equal(AUDIO_LIMITS.premium.maxAssets, 25);
  assert.equal(AUDIO_LIMITS.premium.maxFileBytes, 10 * 1024 * 1024);
  assert.equal(AUDIO_LIMITS.premium.maxStorageBytes, 250 * 1024 * 1024);
});


test("24-hour TTS pass unlocks Premium speech limits without unlocking Premium sound features", () => {
  const assetId = "12345678-1234-1234-1234-123456789abc";
  const config = sanitizeAudioConfig({
    version: 1,
    defaults: {
      tts: {
        enabled: true, voice: "pass-voice", rate: 2, pitch: 0.5,
        maxChars: 240, cooldownMs: 500, blockedWords: Array(100).fill("blocked"),
      },
      soundAlerts: {
        events: Object.fromEntries(AUDIO_EVENT_KINDS.map(kind => [
          kind, { enabled: true, assetId },
        ])),
      },
    },
    platformOverrides: { twitch: { tts: { voice: "platform-voice" } } },
  });
  assert.ok(config);
  const limited = applyAudioTtsPassLimits(config);
  assert.equal(limited.defaults.tts.voice, "pass-voice");
  assert.equal(limited.defaults.tts.maxChars, 240);
  assert.equal(limited.defaults.tts.cooldownMs, 500);
  assert.equal(limited.defaults.tts.rate, 2);
  assert.equal(limited.defaults.tts.blockedWords.length, 100);
  assert.equal(AUDIO_EVENT_KINDS.filter(kind => limited.defaults.soundAlerts.events[kind].assetId).length, 3);
  assert.deepEqual(limited.platformOverrides, {});
});
