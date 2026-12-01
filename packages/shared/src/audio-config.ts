export const AUDIO_PROVIDERS = ["twitch", "youtube", "tiktok"] as const;
export type AudioProvider = typeof AUDIO_PROVIDERS[number];

export const AUDIO_EVENT_KINDS = [
  "follow", "subscription", "gift", "bits", "super_chat", "super_sticker",
  "raid", "like", "share", "member_join", "donation",
] as const;
export type AudioEventKind = typeof AUDIO_EVENT_KINDS[number];

export type TtsSettings = {
  enabled: boolean;
  speakChat: boolean;
  speakEvents: boolean;
  language: string;
  voice: string;
  rate: number;
  pitch: number;
  volume: number;
  maxChars: number;
  cooldownMs: number;
  blockedWords: string[];
};

export type SoundMapping = { enabled: boolean; assetId: string | null; volume: number };
export type SoundSettings = { enabled: boolean; volume: number; events: Record<AudioEventKind, SoundMapping> };
export type AudioProfile = { tts: TtsSettings; soundAlerts: SoundSettings };
export type AudioConfig = {
  version: 1;
  defaults: AudioProfile;
  platformOverrides: Partial<Record<AudioProvider, Partial<{
    tts: Partial<TtsSettings>;
    soundAlerts: Partial<Omit<SoundSettings, "events">> & { events?: Partial<Record<AudioEventKind, Partial<SoundMapping>>> };
  }>>>;
};

const eventKinds = AUDIO_EVENT_KINDS as readonly string[];
const clamp = (value: unknown, min: number, max: number, fallback: number) =>
  typeof value === "number" && Number.isFinite(value) ? Math.min(max, Math.max(min, value)) : fallback;
const bool = (value: unknown, fallback: boolean) => typeof value === "boolean" ? value : fallback;
const cleanText = (value: unknown, max: number, fallback: string) =>
  typeof value === "string" ? value.replace(/[\u0000-\u001f\u007f]/g, "").trim().slice(0, max) || fallback : fallback;

export const DEFAULT_AUDIO_CONFIG: AudioConfig = {
  version: 1,
  defaults: {
    tts: {
      enabled: false, speakChat: false, speakEvents: false, language: "en-US",
      voice: "default", rate: 1, pitch: 1, volume: 0.8, maxChars: 160,
      cooldownMs: 1800, blockedWords: [],
    },
    soundAlerts: {
      enabled: false, volume: 0.8,
      events: Object.fromEntries(AUDIO_EVENT_KINDS.map(kind => [kind, {
        enabled: true, assetId: null, volume: 1,
      }])) as Record<AudioEventKind, SoundMapping>,
    },
  },
  platformOverrides: {},
};

function sanitizeTts(value: unknown, fallback: TtsSettings): TtsSettings {
  const input = value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : {};
  const words = Array.isArray(input.blockedWords)
    ? input.blockedWords.filter((entry): entry is string => typeof entry === "string")
      .map(entry => entry.replace(/[\u0000-\u001f\u007f]/g, "").trim().toLowerCase().slice(0, 40))
      .filter(Boolean).slice(0, 100)
    : fallback.blockedWords;
  return {
    enabled: bool(input.enabled, fallback.enabled),
    speakChat: bool(input.speakChat, fallback.speakChat),
    speakEvents: bool(input.speakEvents, fallback.speakEvents),
    language: cleanText(input.language, 24, fallback.language),
    voice: cleanText(input.voice, 80, fallback.voice),
    rate: clamp(input.rate, 0.5, 2, fallback.rate),
    pitch: clamp(input.pitch, 0.5, 2, fallback.pitch),
    volume: clamp(input.volume, 0, 1, fallback.volume),
    maxChars: Math.round(clamp(input.maxChars, 40, 240, fallback.maxChars)),
    cooldownMs: Math.round(clamp(input.cooldownMs, 500, 15000, fallback.cooldownMs)),
    blockedWords: words,
  };
}

function sanitizeSounds(value: unknown, fallback: SoundSettings): SoundSettings {
  const input = value && typeof value === "object" && !Array.isArray(value) ? value as Record<string, unknown> : {};
  const suppliedEvents = input.events && typeof input.events === "object" && !Array.isArray(input.events)
    ? input.events as Record<string, unknown> : {};
  const events = {} as Record<AudioEventKind, SoundMapping>;
  for (const kind of AUDIO_EVENT_KINDS) {
    const mapping = suppliedEvents[kind] && typeof suppliedEvents[kind] === "object"
      ? suppliedEvents[kind] as Record<string, unknown> : {};
    events[kind] = {
      enabled: bool(mapping.enabled, fallback.events[kind].enabled),
      assetId: typeof mapping.assetId === "string" && /^[0-9a-f-]{36}$/i.test(mapping.assetId)
        ? mapping.assetId : mapping.assetId === null ? null : fallback.events[kind].assetId,
      volume: clamp(mapping.volume, 0, 1, fallback.events[kind].volume),
    };
  }
  return {
    enabled: bool(input.enabled, fallback.enabled),
    volume: clamp(input.volume, 0, 1, fallback.volume),
    events,
  };
}

export function sanitizeAudioConfig(value: unknown): AudioConfig | null {
  if (!value || typeof value !== "object" || Array.isArray(value)) return null;
  const input = value as Record<string, unknown>;
  if (input.version !== 1) return null;
  const defaults = input.defaults && typeof input.defaults === "object" && !Array.isArray(input.defaults)
    ? input.defaults as Record<string, unknown> : {};
  const fallback = DEFAULT_AUDIO_CONFIG.defaults;
  const defaultProfile: AudioProfile = {
    tts: sanitizeTts(defaults.tts, fallback.tts),
    soundAlerts: sanitizeSounds(defaults.soundAlerts, fallback.soundAlerts),
  };
  const platformInput = input.platformOverrides && typeof input.platformOverrides === "object" && !Array.isArray(input.platformOverrides)
    ? input.platformOverrides as Record<string, unknown> : {};
  const platformOverrides: AudioConfig["platformOverrides"] = {};
  for (const provider of AUDIO_PROVIDERS) {
    const entry = platformInput[provider];
    if (!entry || typeof entry !== "object" || Array.isArray(entry)) continue;
    const override = entry as Record<string, unknown>;
    platformOverrides[provider] = {
      ...(override.tts && typeof override.tts === "object" && !Array.isArray(override.tts)
        ? { tts: sanitizeTts(override.tts, defaultProfile.tts) } : {}),
      ...(override.soundAlerts && typeof override.soundAlerts === "object" && !Array.isArray(override.soundAlerts)
        ? { soundAlerts: sanitizeSounds(override.soundAlerts, defaultProfile.soundAlerts) } : {}),
    };
  }
  return { version: 1, defaults: defaultProfile, platformOverrides };
}

export function resolveAudioProfile(config: AudioConfig, provider: AudioProvider): AudioProfile {
  const override = config.platformOverrides[provider];
  const tts = { ...config.defaults.tts, ...(override?.tts ?? {}) };
  const defaultSounds = config.defaults.soundAlerts;
  const overrideSounds = override?.soundAlerts;
  const events = { ...defaultSounds.events };
  for (const kind of AUDIO_EVENT_KINDS) {
    const eventOverride = overrideSounds?.events?.[kind];
    if (eventOverride) events[kind] = { ...events[kind], ...eventOverride };
  }
  return {
    tts,
    soundAlerts: {
      enabled: overrideSounds?.enabled ?? defaultSounds.enabled,
      volume: overrideSounds?.volume ?? defaultSounds.volume,
      events,
    },
  };
}

export type AudioTier = "free" | "premium";
export const AUDIO_LIMITS = {
  free: { maxStorageBytes: 20 * 1024 * 1024, maxAssets: 5, maxFileBytes: 3 * 1024 * 1024, maxDurationMs: 8000, uploadsPerMonth: 20, classAOperationsPerMonth: 100, classBOperationsPerMonth: 8000, maxCustomSoundMappings: 3, maxTtsChars: 120, minTtsCooldownMs: 2500, minTtsRate: 0.75, maxTtsRate: 1.25, maxBlockedWords: 10 },
  premium: { maxStorageBytes: 250 * 1024 * 1024, maxAssets: 25, maxFileBytes: 10 * 1024 * 1024, maxDurationMs: 15000, uploadsPerMonth: 100, classAOperationsPerMonth: 4000, classBOperationsPerMonth: 40000, maxCustomSoundMappings: AUDIO_EVENT_KINDS.length, maxTtsChars: 240, minTtsCooldownMs: 500, minTtsRate: 0.5, maxTtsRate: 2, maxBlockedWords: 100 },
} as const;

function limitAudioProfile(profile: AudioProfile, tier: AudioTier): AudioProfile {
  const limits = AUDIO_LIMITS[tier];
  let remaining = limits.maxCustomSoundMappings;
  const events = {} as SoundSettings["events"];
  for (const kind of AUDIO_EVENT_KINDS) {
    const mapping = profile.soundAlerts.events[kind];
    if (mapping.assetId && remaining <= 0) events[kind] = { ...mapping, assetId: null };
    else {
      events[kind] = mapping;
      if (mapping.assetId) remaining -= 1;
    }
  }
  const tts = profile.tts;
  const rate = (value: number) => Math.max(limits.minTtsRate, Math.min(limits.maxTtsRate, value));
  return {
    tts: {
      // Voice selection is a setting, not a Premium-only usage limit.
      ...tts,
      rate: rate(tts.rate),
      pitch: rate(tts.pitch),
      maxChars: Math.min(tts.maxChars, limits.maxTtsChars),
      cooldownMs: Math.max(tts.cooldownMs, limits.minTtsCooldownMs),
      blockedWords: tts.blockedWords.slice(0, limits.maxBlockedWords),
    },
    soundAlerts: { ...profile.soundAlerts, events },
  };
}

export function applyAudioTierLimits(config: AudioConfig, tier: AudioTier): AudioConfig {
  const defaults = limitAudioProfile(config.defaults, tier);
  const platformOverrides: AudioConfig["platformOverrides"] = {};
  if (tier === "premium") {
    for (const provider of AUDIO_PROVIDERS) {
      if (!config.platformOverrides[provider]) continue;
      platformOverrides[provider] = limitAudioProfile(resolveAudioProfile(config, provider), tier);
    }
  }
  return { version: 1, defaults, platformOverrides };
}

/** A 24-hour pass raises TTS usage limits only; sound storage and mappings stay on Free limits. */
export function applyAudioTtsPassLimits(config: AudioConfig): AudioConfig {
  const free = applyAudioTierLimits(config, "free");
  const premiumTts = limitAudioProfile(config.defaults, "premium").tts;
  return {
    ...free,
    defaults: { ...free.defaults, tts: premiumTts },
  };
}
export type WavInfo = { sampleRate: number; channels: number; bitsPerSample: number; durationMs: number; dataOffset: number; dataBytes: number };

export function inspectWav(bytes: Uint8Array, maxDurationMs: number): WavInfo | null {
  if (bytes.length < 44 || bytes.length > 10 * 1024 * 1024) return null;
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const ascii = (offset: number, length: number) => String.fromCharCode(...bytes.subarray(offset, offset + length));
  if (ascii(0, 4) !== "RIFF" || ascii(8, 4) !== "WAVE") return null;
  let offset = 12;
  let format = 0, channels = 0, sampleRate = 0, bits = 0, dataOffset = -1, dataBytes = 0;
  while (offset + 8 <= bytes.length) {
    const id = ascii(offset, 4);
    const size = view.getUint32(offset + 4, true);
    const start = offset + 8;
    if (size > bytes.length - start) return null;
    if (id === "fmt ") {
      if (size < 16) return null;
      format = view.getUint16(start, true);
      channels = view.getUint16(start + 2, true);
      sampleRate = view.getUint32(start + 4, true);
      bits = view.getUint16(start + 14, true);
    } else if (id === "data") {
      dataOffset = start;
      dataBytes = size;
    }
    offset = start + size + (size & 1);
  }
  if (format !== 1 || (channels !== 1 && channels !== 2) || bits !== 16
      || ![22050, 24000, 32000, 44100, 48000].includes(sampleRate)
      || dataOffset < 0 || dataBytes < 2 || dataBytes % (channels * 2) !== 0) return null;
  const durationMs = dataBytes / (sampleRate * channels * 2) * 1000;
  if (!Number.isFinite(durationMs) || durationMs > maxDurationMs) return null;
  return { sampleRate, channels, bitsPerSample: bits, durationMs: Math.round(durationMs), dataOffset, dataBytes };
}
