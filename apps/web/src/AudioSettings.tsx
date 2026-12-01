import { useEffect, useMemo, useRef, useState } from "react";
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
  limits: Limits; storageAvailable: boolean; hasTtsPass: boolean;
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
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [previewUrl, setPreviewUrl] = useState("");
  const [activeSoundPreview, setActiveSoundPreview] = useState<AudioEventKind | null>(null);
  const [ttsPreviewing, setTtsPreviewing] = useState(false);
  const soundPreviewAudioRef = useRef<HTMLAudioElement | null>(null);
  const soundPreviewUrlRef = useRef<string | null>(null);
  const soundPreviewRequestRef = useRef(0);
  const [notice, setNotice] = useState("");
  const [error, setError] = useState("");

  const reload = async (preserveConfig = false) => {
    setLoading(true);
    setError("");
    try {
      const fetchAudio = () => fetch("/api/v1/audio", {
        credentials: "include", cache: "no-store",
      });
      let response = await fetchAudio();
      let result = await response.json().catch(() => ({}));
      if (response.status === 401) {
        // The dashboard is mounted only after its sign-in check. Revalidate once in
        // case the browser refreshed its session cookie while the panel was loading.
        const sessionResponse = await fetch("/api/auth/get-session", {
          credentials: "include", cache: "no-store",
        });
        const session = await sessionResponse.json().catch(() => null);
        if (!sessionResponse.ok || !session?.user?.id) {
          throw new Error("Your RiftPulse sign-in session has expired. Sign in again to load audio settings.");
        }
        response = await fetchAudio();
        result = await response.json().catch(() => ({}));
      }
      if (!response.ok) {
        const message = result?.error?.message;
        if (response.status === 401) {
          throw new Error("Your dashboard session is active, but the audio service could not verify it. Refresh the page and try again.");
        }
        throw new Error(message || "Could not load audio settings.");
      }
      const data = result as AudioPayload;
      setPayload(data);
      setConfig(data.config ?? DEFAULT_AUDIO_CONFIG);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not load audio settings.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void reload(); }, []);
  useEffect(() => {
    if (!previewUrl) return;
    return () => URL.revokeObjectURL(previewUrl);
  }, [previewUrl]);

  useEffect(() => () => {
    soundPreviewRequestRef.current += 1;
    soundPreviewAudioRef.current?.pause();
    soundPreviewAudioRef.current = null;
    if (soundPreviewUrlRef.current) URL.revokeObjectURL(soundPreviewUrlRef.current);
    soundPreviewUrlRef.current = null;
    window.speechSynthesis?.cancel();
  }, []);

  const hasOverride = selectedProvider !== "default"
    && !!config?.platformOverrides[selectedProvider];
  const profile = useMemo(() => {
    if (!config) return DEFAULT_AUDIO_CONFIG.defaults;
    return selectedProvider === "default"
      ? config.defaults : resolveAudioProfile(config, selectedProvider);
  }, [config, selectedProvider]);

  useEffect(() => {
    const kind = activeSoundPreview;
    const audio = soundPreviewAudioRef.current;
    if (!kind || !audio || audio.paused) return;
    const eventVolume = profile.soundAlerts.events[kind]?.volume ?? 1;
    audio.volume = Math.max(0, Math.min(1, profile.soundAlerts.volume * eventVolume));
  }, [activeSoundPreview, profile.soundAlerts.volume, profile.soundAlerts.events]);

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
      setNotice("Library preview is playing on this website. Event previews below use the saved alert volume.");
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : "Could not load this sound preview.");
    }
  };

  const stopSoundPreview = () => {
    soundPreviewRequestRef.current += 1;
    soundPreviewAudioRef.current?.pause();
    soundPreviewAudioRef.current = null;
    if (soundPreviewUrlRef.current) URL.revokeObjectURL(soundPreviewUrlRef.current);
    soundPreviewUrlRef.current = null;
    setActiveSoundPreview(null);
  };

  const previewEvent = async (kind: AudioEventKind) => {
    const mapping = profile.soundAlerts.events[kind];
    const asset = payload?.assets.find(item => item.id === mapping.assetId);
    if (!asset) {
      setError("Choose a sound for " + eventNames[kind] + " before previewing it.");
      return;
    }
    setNotice(""); setError("");
    stopSoundPreview();
    const requestId = ++soundPreviewRequestRef.current;
    try {
      const response = await fetch(`/api/v1/audio/assets/${asset.id}/content`, { credentials: "include" });
      if (!response.ok) throw new Error("Could not load this event sound preview.");
      const url = URL.createObjectURL(await response.blob());
      if (requestId !== soundPreviewRequestRef.current) {
        URL.revokeObjectURL(url);
        return;
      }
      const audio = new Audio(url);
      audio.preload = "auto";
      audio.volume = Math.max(0, Math.min(1, profile.soundAlerts.volume * mapping.volume));
      soundPreviewUrlRef.current = url;
      soundPreviewAudioRef.current = audio;
      setActiveSoundPreview(kind);
      audio.onended = () => {
        if (soundPreviewAudioRef.current !== audio) return;
        soundPreviewAudioRef.current = null;
        if (soundPreviewUrlRef.current) URL.revokeObjectURL(soundPreviewUrlRef.current);
        soundPreviewUrlRef.current = null;
        setActiveSoundPreview(null);
      };
      audio.onerror = () => {
        if (soundPreviewAudioRef.current !== audio) return;
        stopSoundPreview();
        setError("This sound could not be played by the browser.");
      };
      await audio.play();
      setNotice(eventNames[kind] + " preview is playing at " + Math.round(audio.volume * 100) + "% effective volume.");
    } catch (cause) {
      if (requestId === soundPreviewRequestRef.current) stopSoundPreview();
      setError(cause instanceof Error ? cause.message : "Could not play this event sound.");
    }
  };

  const previewTts = () => {
    setNotice(""); setError("");
    if (!("speechSynthesis" in window) || typeof window.SpeechSynthesisUtterance === "undefined") {
      setError("This browser does not support speech previews. Your paired Beat Saber mod will still use its configured TTS runtime.");
      return;
    }
    const synthesis = window.speechSynthesis;
    synthesis.cancel();
    const settings = profile.tts;
    const utterance = new SpeechSynthesisUtterance("this is a RiftPulse tts preview");
    utterance.lang = settings.language.trim() || "en-US";
    // Match the Beat Saber runtimes' supported rate and pitch range.
    utterance.rate = Math.max(0.5, Math.min(2, settings.rate));
    utterance.pitch = Math.max(0.5, Math.min(2, settings.pitch));
    utterance.volume = Math.max(0, Math.min(1, settings.volume));
    const voices = synthesis.getVoices();
    const requestedVoice = settings.voice.trim().toLowerCase();
    const selectedVoice = requestedVoice && requestedVoice !== "default"
      ? voices.find(voice => voice.name.toLowerCase() === requestedVoice)
        ?? voices.find(voice => voice.name.toLowerCase().includes(requestedVoice))
      : voices.find(voice => voice.lang.toLowerCase() === utterance.lang.toLowerCase())
        ?? voices.find(voice => voice.lang.toLowerCase().startsWith(utterance.lang.split("-")[0].toLowerCase()));
    if (selectedVoice) utterance.voice = selectedVoice;
    utterance.onstart = () => setTtsPreviewing(true);
    utterance.onend = () => setTtsPreviewing(false);
    utterance.onerror = () => {
      setTtsPreviewing(false);
      setError("The browser could not play the TTS preview. Check that your device has a voice installed for this language.");
    };
    setTtsPreviewing(true);
    synthesis.speak(utterance);
    setNotice("TTS preview uses your current language, matching browser voice when available, speech rate, pitch, and volume. In-game playback still uses the paired mod's voice runtime.");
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
        <span className={`audio-plan-pill ${payload?.tier === "premium" ? "premium" : payload?.hasTtsPass ? "pass" : "free"}`}>{payload?.tier === "premium" ? "RIFTPULSE PREMIUM" : payload?.hasTtsPass ? "24H TTS PASS" : "FREE PLAN"}</span>
        <button className="audio-plan-action" onClick={() => window.location.assign("/pricing")}>View pricing</button>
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
            <p className="audio-hint">{payload.tier === "premium" ? "All shared TTS settings are available. Premium also adds separate Twitch, YouTube, and TikTok profiles." : payload.hasTtsPass ? "All shared TTS settings are available. Your 24-hour pass temporarily raises TTS limits; per-platform profiles and expanded sound storage remain Premium features." : "Free includes the full shared TTS settings. Premium raises TTS limits and adds separate platform profiles and expanded sound storage."}</p>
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
              <div className="audio-card-title"><div><b><Headphones size={17} /> Text-to-Speech</b><small>Enable or disable TTS from the in-game RiftPulse audio menu. Configure voice, language and speech behavior here.</small></div>
              </div>
              <div className="audio-field-grid">
                <label>Language<input value={profile.tts.language} disabled={selectedProvider !== "default" && !hasOverride} maxLength={24} onChange={event => updateTts({ language: event.target.value })} placeholder="en-US" /></label>
                <label>PCVR voice name (Quest uses its system voice)<input value={profile.tts.voice} disabled={selectedProvider !== "default" && !hasOverride} maxLength={80} onChange={event => updateTts({ voice: event.target.value })} placeholder="default" /></label>
              </div>
              <div className="audio-check-row">
                <label><input type="checkbox" checked={profile.tts.speakChat} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ speakChat: event.target.checked })} /> Speak chat</label>
                <label><input type="checkbox" checked={profile.tts.speakEvents} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ speakEvents: event.target.checked })} /> Speak event announcements</label>
              </div>
              <label className="audio-range">Speech rate <b>{profile.tts.rate.toFixed(2)}×</b><input type="range" min={payload.limits.minTtsRate} max={payload.limits.maxTtsRate} step="0.05" value={profile.tts.rate} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ rate: Number(event.target.value) })} /></label>
              <label className="audio-range">Pitch <b>{profile.tts.pitch.toFixed(2)}×</b><input type="range" min={payload.limits.minTtsRate} max={payload.limits.maxTtsRate} step="0.05" value={profile.tts.pitch} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ pitch: Number(event.target.value) })} /></label>
              <label className="audio-range">TTS volume <b>{Math.round(profile.tts.volume * 100)}%</b><input type="range" min="0" max="1" step="0.05" value={profile.tts.volume} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ volume: Number(event.target.value) })} /></label>
              <button className="audio-tts-preview-button" onClick={previewTts} disabled={selectedProvider !== "default" && !hasOverride}>
                <Volume2 size={15} /> {ttsPreviewing ? "Speaking preview…" : "Preview TTS"}
              </button>
              <label>Blocked words (comma-separated)<input value={profile.tts.blockedWords.join(", ")} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateTts({ blockedWords: event.target.value.split(",").map(word => word.trim().toLowerCase()).filter(Boolean).slice(0, payload.limits.maxBlockedWords) })} placeholder="word1, word2" /></label>
              <p className="audio-hint">PCVR uses the named installed Windows voice. Quest uses the headset's default Android voice. The mod applies message limits, blocked-word filtering, cooldowns, and a bounded speech queue.</p>
            </article>

            <article className="audio-card">
              <div className="audio-card-title"><div><b><Bell size={17} /> Sound Alerts</b><small>Enable or disable alerts from the in-game RiftPulse audio menu. Choose WAV files and configure their volume here.</small></div>
              </div>
              <label className="audio-range">Master alert volume <b>{Math.round(profile.soundAlerts.volume * 100)}%</b><input type="range" min="0" max="1" step="0.05" value={profile.soundAlerts.volume} disabled={selectedProvider !== "default" && !hasOverride} onChange={event => updateSounds({ volume: Number(event.target.value) })} /></label>
              <p className="audio-hint">Each Preview uses the selected event sound at event volume × master alert volume. Changing either slider updates a preview that is currently playing.</p>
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
                    <button className="audio-event-preview-button" disabled={!mapping.assetId || (selectedProvider !== "default" && !hasOverride)} onClick={() => void previewEvent(kind)}>
                      <Volume2 size={13} /> {activeSoundPreview === kind ? "Playing…" : "Preview"}
                    </button>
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
          <p className="audio-hint audio-premium-note">Every signed-in plan can configure the shared TTS settings. Free, Premium, and the 24-hour pass differ only in enforced usage limits; Premium also adds per-platform profiles and expanded sound features. Your access follows your account across paired PCVR and Quest devices. Visit Prices to compare plans.</p>
        </>
      )}
    </section>
  );
}
