import { useEffect, useMemo, useState } from "react";
import { AudioLines, Bell, Check, CloudUpload, Headphones, Music2, RefreshCw, Trash2, Volume2 } from "lucide-react";
import {
  AUDIO_EVENT_KINDS, AUDIO_PROVIDERS, DEFAULT_AUDIO_CONFIG, resolveAudioProfile,
} from "../../../packages/shared/src/audio-config.ts";
import type {
  AudioConfig, AudioEventKind, AudioProvider, TtsSettings, SoundSettings,
} from "../../../packages/shared/src/audio-config.ts";

type AudioAsset = {
  id: string; name: string; mimeType: string; bytes: number;
  durationMs: number; sha256: string; createdAt: string;
};
type Limits = {
  maxStorageBytes: number; maxAssets: number; maxFileBytes: number;
  maxDurationMs: number; uploadsPerMonth: number;
  classAOperationsPerMonth: number; classBOperationsPerMonth: number;
  maxCustomSoundMappings: number; maxTtsChars: number; minTtsCooldownMs: number;
  minTtsRate: number; maxTtsRate: number; maxBlockedWords: number; 
};
type AudioPayload = {
  config: AudioConfig; assets: AudioAsset[]; tier: "free" | "premium";
  limits: Limits; storageAvailable: boolean; billingReady: boolean; billingPortalReady: boolean;
  usage: { assetCount: number; usedBytes: number; uploads: number; classAOperations: number; classBDownloads: number };
};
const providerNames: Record<AudioProvider, string> = {
  twitch: "Twitch", youtube: "YouTube", tiktok: "TikTok LIVE",
};
const eventNames: Record<AudioEventKind, string> = {
  follow: "Follows",
  subscription: "Subscriptions / memberships",
  gift: "Gifts",
  bits: "Bits / cheers",
  super_chat: "Super Chats",
  super_sticker: "Super Stickers",
  raid: "Raids",
  like: "Likes",
  share: "Shares",
  member_join: "Member joined",
  donation: "Donation",
};
const bytesLabel = (value: number) => value >= 1024 * 1024
  ? (value / (1024 * 1024)).toFixed(value >= 100 * 1024 * 1024 ? 0 : 1) + " MB"
  : Math.max(1, Math.round(value / 1024)) + " KB";

export default function AudioSettingsPanel() {
  const [payload, setPayload] = useState<AudioPayload | null>(null);
  const [config, setConfig] = useState<AudioConfig | null>(null);
  const [selectedProvider, setSelectedProvider] = useState<"default" | AudioProvider>("default");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [billingBusy, setBillingBusy] = useState(false);
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [previewUrl, setPreviewUrl] = useState("");
  const [notice, setNotice] = useState("");
  const [error, setError] = useState("");

  const reload = async (preserveConfig = false) => {
    setLoading(true);
    setError("");
    try {
      const response = await fetch("/api/v1/audio", { credentials: "include", cache: "no-store" });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not load audio settings.");
      const data = result as AudioPayload;
      setPayload(data);
      setConfig(data.config ?? DEFAULT_AUDIO_CONFIG);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not load audio settings.");
    } finally {
      setLoading(false);
    }
  };

  const startBillingAction = async () => {
    if (!payload) return;
    setBillingBusy(true); setError(""); setNotice("");
    try {
      const endpoint = payload.tier === "premium" ? "/api/v1/billing/portal" : "/api/v1/billing/checkout";
      const response = await fetch(endpoint, { method: "POST", credentials: "include" });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not open Premium billing.");
      if (typeof result.url !== "string") throw new Error("Stripe did not return a billing URL.");
      window.location.assign(result.url);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not open Premium billing.");
    } finally { setBillingBusy(false); }
  };
  useEffect(() => { void reload(); }, []);
  useEffect(() => {
    if (!previewUrl) return;
    return () => URL.revokeObjectURL(previewUrl);
  }, [previewUrl]);

  const hasOverride = selectedProvider !== "default"
    && !!config?.platformOverrides[selectedProvider];
  const profile = useMemo(() => {
    if (!config) return DEFAULT_AUDIO_CONFIG.defaults;
    return selectedProvider === "default"
      ? config.defaults : resolveAudioProfile(config, selectedProvider);
  }, [config, selectedProvider]);

  const updateDefaultProfile = (update: (current: AudioConfig["defaults"]) => AudioConfig["defaults"]) => {
    setConfig(current => current ? { ...current, defaults: update(current.defaults) } : current);
  };
  const updateTts = (patch: Partial<TtsSettings>) => {
    if (selectedProvider === "default") {
      updateDefaultProfile(current => ({ ...current, tts: { ...current.tts, ...patch } }));
      return;
    }
    const provider = selectedProvider;
    setConfig(current => {
      if (!current) return current;
      const effective = resolveAudioProfile(current, provider);
      return {
        ...current,
        platformOverrides: {
          ...current.platformOverrides,
          [provider]: {
            ...current.platformOverrides[provider],
            tts: { ...effective.tts, ...patch },
          },
        },
      };
    });
  };
  const updateSounds = (patch: Partial<SoundSettings>) => {
    if (selectedProvider === "default") {
      updateDefaultProfile(current => ({
        ...current, soundAlerts: {
          ...current.soundAlerts, ...patch,
          events: patch.events ? { ...current.soundAlerts.events, ...patch.events } : current.soundAlerts.events,
        },
      }));
      return;
    }
    const provider = selectedProvider;
    setConfig(current => {
      if (!current) return current;
      const effective = resolveAudioProfile(current, provider);
      return {
        ...current,
        platformOverrides: {
          ...current.platformOverrides,
          [provider]: {
            ...current.platformOverrides[provider],
            soundAlerts: {
              ...effective.soundAlerts, ...patch,
              events: patch.events ? { ...effective.soundAlerts.events, ...patch.events } : effective.soundAlerts.events,
            },
          },
        },
      };
    });
  };

  const toggleOverrides = (enabled: boolean) => {
    if (selectedProvider === "default") return;
    const provider = selectedProvider;
    setConfig(current => {
      if (!current) return current;
      const platformOverrides = { ...current.platformOverrides };
      if (!enabled) delete platformOverrides[provider];
      else platformOverrides[provider] = {
        tts: { ...current.defaults.tts },
        soundAlerts: { ...current.defaults.soundAlerts, events: { ...current.defaults.soundAlerts.events } },
      };
      return { ...current, platformOverrides };
    });
  };

  const save = async () => {
    if (!config) return;
    setSaving(true); setNotice(""); setError("");
    try {
      const response = await fetch("/api/v1/audio/config", {
        method: "PUT", credentials: "include",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(config),
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not save audio settings.");
      setConfig(result.config ?? config);
      setNotice("Audio settings saved. Paired mods will refresh their settings automatically.");
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not save audio settings.");
    } finally {
      setSaving(false);
    }
  };

  const upload = async () => {
    if (!selectedFile) return;
    setUploading(true); setNotice(""); setError("");
    try {
      const form = new FormData();
      form.append("file", selectedFile);
      form.append("name", selectedFile.name.replace(/\.wav$/i, ""));
      const response = await fetch("/api/v1/audio/assets", {
        method: "POST", credentials: "include", body: form,
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not upload this sound.");
      setSelectedFile(null);
      setNotice("Sound uploaded. Assign it to one or more event types, then save your settings.");
      await reload();
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not upload this sound.");
    } finally {
      setUploading(false);
    }
  };

  const preview = async (asset: AudioAsset) => {
    setNotice(""); setError("");
    try {
      const response = await fetch(`/api/v1/audio/assets/${asset.id}/content`, { credentials: "include" });
      if (!response.ok) throw new Error("Could not load this sound preview.");
      const blob = await response.blob();
      setPreviewUrl(URL.createObjectURL(blob));
      setNotice("Preview is playing in the website only. Actual stream alerts play inside Beat Saber.");
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not load this sound preview.");
    }
  };

  const remove = async (asset: AudioAsset) => {
    setNotice(""); setError("");
    try {
      const response = await fetch(`/api/v1/audio/assets/${asset.id}`, {
        method: "DELETE", credentials: "include",
      });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result?.error?.message || "Could not delete this sound.");
      setNotice("Sound deleted. Save your audio settings to keep the cleared assignments.");
      await reload();
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not delete this sound.");
    }
  };

  const setEventMapping = (kind: AudioEventKind, field: "assetId" | "enabled" | "volume", value: string | boolean | number | null) => {
    const current = profile.soundAlerts.events[kind];
    updateSounds({ events: { [kind]: { ...current, [field]: value } } as SoundSettings["events"] });
  };

  return (
    <section className="audio-settings-section" id="audio-settings">
      <div className="section-heading audio-settings-heading">
        <div><div className="section-overline">IN-GAME AUDIO</div><h3>TTS & Sound Alerts</h3>
          <p>Configure speech and custom stream sounds. Playback happens in the paired Beat Saber mod, not on this page.</p></div>
        <span className={`audio-plan-pill ${payload?.tier === "premium" ? "premium" : "free"}`}>{payload?.tier === "premium" ? "RIFTPULSE PREMIUM" : "FREE PLAN"}</span>
        <button className="audio-plan-action" onClick={() => void startBillingAction()} disabled={billingBusy || (payload?.tier === "premium" ? !payload?.billingPortalReady : !payload?.billingReady)}>{billingBusy ? "Opening…" : payload?.tier === "premium" ? "Manage Premium" : payload?.billingReady ? "Upgrade to Premium" : "Premium setup needed"}</button>
      </div>

      {loading ? <div className="audio-state"><RefreshCw size={17} className="spin" /> Loading audio settings…</div> : !config || !payload ? (
        <div className="audio-state audio-error">{error || "Audio settings are unavailable."}<button className="text-button" onClick={() => void reload()}>Retry</button></div>
      ) : (
        <>
          <div className="audio-quota-strip">
            <div><b>{bytesLabel(payload.usage.usedBytes)} / {bytesLabel(payload.limits.maxStorageBytes)}</b><small>Custom audio storage</small></div>
            <div><b>{payload.usage.assetCount} / {payload.limits.maxAssets}</b><small>Sound files</small></div>
            <div><b>{bytesLabel(payload.limits.maxFileBytes)}</b><small>Maximum file size</small></div>
            <div><b>{Math.round(payload.limits.maxDurationMs / 1000)} sec</b><small>Maximum duration</small></div>
            <div><b>{payload.usage.uploads} / {payload.limits.uploadsPerMonth}</b><small>Uploads this month</small></div>
            <div><b>{payload.usage.classAOperations} / {payload.limits.classAOperationsPerMonth}</b><small>R2 writes this month</small></div>
            <div><b>{payload.usage.classBDownloads} / {payload.limits.classBOperationsPerMonth}</b><small>R2 downloads this month</small></div>
          </div>

          <div className="audio-card audio-platform-card">
            <div className="audio-card-title"><div><b>Configuration profile</b><small>One shared default with optional platform-specific overrides.</small></div></div>
            <div className="audio-profile-picker">
            <p className="audio-hint">{payload.tier === "free" ? "Free uses the shared profile. Per-platform overrides and expanded TTS settings are Premium features." : "Premium unlocks separate Twitch, YouTube, and TikTok profiles."}</p>
              <label>Profile
                <select value={selectedProvider} onChange={event => setSelectedProvider(event.target.value as "default" | AudioProvider)}>
                  <option value="default">Shared default</option>
                  {AUDIO_PROVIDERS.map(provider => <option value={provider} key={provider} disabled={payload.tier !== "premium"}>{providerNames[provider]}{payload.tier !== "premium" ? " (Premium)" : ""}</option>)}
                </select>
              </label>
              {selectedProvider !== "default" && <label className="audio-override-toggle">
                <input type="checkbox" checked={hasOverride} disabled={payload.tier !== "premium"} onChange={event => toggleOverrides(event.target.checked)} />
                Override shared defaults for {providerNames[selectedProvider]}
              </label>}
            </div>
          </div>

          <div className="audio-settings-grid">
            <article className="audio-card">
              <div className="audio-card-title"><div><b><Headphones size={17} /> Text-to-Speech</b><small>Offline voice synthesis through the installed game audio runtime.</small></div>
                <label className="audio-switch"><input type="checkbox" checked={profile.tts.enabled} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ enabled: event.target.checked })} /><span /></label>
              </div>
              <div className="audio-field-grid">
                <label>Language<input value={profile.tts.language} disabled={selectedProvider !== "default" && !hasOverride} maxLength={24} onChange={event => updateTts({ language: event.target.value })} placeholder="en-US" /></label>
                <label>PCVR voice name (Quest uses its system voice)<input value={profile.tts.voice} disabled={payload.tier !== "premium" || (selectedProvider !== "default" && !hasOverride)} maxLength={80} onChange={event => updateTts({ voice: event.target.value })} placeholder="default" /></label>
              </div>
              <div className="audio-check-row">
                <label><input type="checkbox" checked={profile.tts.speakChat} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ speakChat: event.target.checked })} /> Speak chat</label>
                <label><input type="checkbox" checked={profile.tts.speakEvents} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ speakEvents: event.target.checked })} /> Speak event announcements</label>
              </div>
              <label className="audio-range">Speech rate <b>{profile.tts.rate.toFixed(2)}×</b><input type="range" min={payload.limits.minTtsRate} max={payload.limits.maxTtsRate} step="0.05" value={profile.tts.rate} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ rate: Number(event.target.value) })} /></label>
              <label className="audio-range">Pitch <b>{profile.tts.pitch.toFixed(2)}×</b><input type="range" min={payload.limits.minTtsRate} max={payload.limits.maxTtsRate} step="0.05" value={profile.tts.pitch} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ pitch: Number(event.target.value) })} /></label>
              <label className="audio-range">TTS volume <b>{Math.round(profile.tts.volume * 100)}%</b><input type="range" min="0" max="1" step="0.05" value={profile.tts.volume} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ volume: Number(event.target.value) })} /></label>
              <label>Blocked words (comma-separated)<input value={profile.tts.blockedWords.join(", ")} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ blockedWords: event.target.value.split(",").map(word => word.trim().toLowerCase()).filter(Boolean).slice(0, payload.limits.maxBlockedWords) })} placeholder="word1, word2" /></label>
              <p className="audio-hint">PCVR uses the named installed Windows voice. Quest uses the headset's default Android voice. The mod applies message limits, blocked-word filtering, cooldowns, and a bounded speech queue.</p>
            </article>

            <article className="audio-card">
              <div className="audio-card-title"><div><b><Bell size={17} /> Sound Alerts</b><small>Choose one uploaded WAV file for each supported event.</small></div>
                <label className="audio-switch"><input type="checkbox" checked={profile.soundAlerts.enabled} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateSounds({ enabled: event.target.checked })} /><span /></label>
              </div>
              <label className="audio-range">Master alert volume <b>{Math.round(profile.soundAlerts.volume * 100)}%</b><input type="range" min="0" max="1" step="0.05" value={profile.soundAlerts.volume} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateSounds({ volume: Number(event.target.value) })} /></label>
              <div className="audio-event-list">
                {AUDIO_EVENT_KINDS.map(kind => {
                  const mapping = profile.soundAlerts.events[kind];
                  const assignedCount = AUDIO_EVENT_KINDS.filter(event => !!profile.soundAlerts.events[event].assetId).length;
                  const mappingLocked = payload.tier === "free" && !mapping.assetId && assignedCount >= payload.limits.maxCustomSoundMappings;
                  return <div className="audio-event-row" key={kind}>
                    <label className="audio-event-enable"><input type="checkbox" checked={mapping.enabled} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => setEventMapping(kind, "enabled", event.target.checked)} /><span>{eventNames[kind]}</span></label>
                    <select aria-label={`${eventNames[kind]} sound`} value={mapping.assetId ?? ""} disabled={mappingLocked || (selectedProvider !== "default" && !hasOverride)} onChange={event => setEventMapping(kind, "assetId", event.target.value || null)}>
                      <option value="">No sound</option>
                      {payload.assets.map(asset => <option value={asset.id} key={asset.id}>{asset.name}</option>)}
                    </select>
                    <input aria-label={`${eventNames[kind]} volume`} type="range" min="0" max="1" step="0.05" value={mapping.volume} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => setEventMapping(kind, "volume", Number(event.target.value))} />
                  </div>;
                })}
              </div>
            </article>
          </div>

          <article className="audio-card audio-assets-card">
            <div className="audio-card-title"><div><b><Music2 size={17} /> Your sound library</b><small>PCM 16-bit WAV only. Uploads are private to your account.</small></div></div>
            {!payload.storageAvailable && <div className="audio-error">Cloud audio storage is not connected to this deployment yet.</div>}
            <div className="audio-upload-row">
              <input type="file" accept=".wav,audio/wav" disabled={!payload.storageAvailable || uploading || payload.usage.assetCount >= payload.limits.maxAssets} onChange={event => setSelectedFile(event.target.files?.[0] ?? null)} />
              <button className="audio-upload-button" disabled={!selectedFile || !payload.storageAvailable || uploading} onClick={() => void upload()}>{uploading ? <RefreshCw size={15} className="spin" /> : <CloudUpload size={15} />}{uploading ? "Uploading…" : "Upload sound"}</button>
            </div>
            <p className="audio-hint">Free: 5 sounds, 20 MB total, 3 MB per file, 8 seconds per sound, 3 custom event mappings, and 120 TTS characters. Premium: 25 sounds, 250 MB total, 10 MB per file, 15 seconds per sound, all event mappings, and 240 TTS characters.</p>
            <div className="audio-assets-list">
              {payload.assets.length === 0 ? <div className="audio-state">No uploaded sounds yet.</div> : payload.assets.map(asset => (
                <div className="audio-asset-row" key={asset.id}>
                  <div><b>{asset.name}</b><small>{bytesLabel(asset.bytes)} · {(asset.durationMs / 1000).toFixed(1)} sec</small></div>
                  <button className="audio-asset-action" onClick={() => void preview(asset)}><Volume2 size={15} /> Preview</button>
                  <button className="audio-asset-action danger" onClick={() => void remove(asset)} aria-label={`Delete ${asset.name}`}><Trash2 size={15} /></button>
                </div>
              ))}
            </div>
            {previewUrl && <audio className="audio-preview-player" controls src={previewUrl} />}
          </article>

          <div className="audio-settings-footer">
            <span>{notice && <><Check size={15} /> {notice}</>}{error && <span className="audio-error">{error}</span>}</span>
            <div><button className="audio-secondary-button" onClick={() => void reload()} disabled={loading}><RefreshCw size={14} /> Refresh</button><button className="audio-save-button" onClick={() => void save()} disabled={saving || loading}>{saving ? "Saving…" : "Save audio settings"}</button></div>
          </div>
          <p className="audio-hint audio-premium-note">Premium quotas are enforced by a signed server-side subscription entitlement. The Upgrade button is enabled after the site owner configures Stripe Checkout and its signed subscription webhook.</p>
        </>
      )}
    </section>
  );
}
