using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Speech.Synthesis;
using Newtonsoft.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace RiftPulse.Pcvr
{
    /// <summary>
    /// Account-configured local speech and cached in-game event audio.
    /// All Unity objects are created/used by Update on the game thread.
    /// </summary>
    internal static class RiftPulseAudioRuntime
    {
        private const string ConfigUrl = "https://app.riftpulse.me/api/v1/device/audio/config";
        private const string AssetUrl = "https://app.riftpulse.me/api/v1/device/audio/assets/";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        private static readonly ConcurrentQueue<Action> PendingMainThread = new ConcurrentQueue<Action>();
        private static readonly HashSet<string> SeenFeedIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Queue<string> SeenFeedOrder = new Queue<string>();
        private static readonly Queue<FeedMessage> WaitingForConfig = new Queue<FeedMessage>();
        private static readonly Dictionary<string, AudioClip> ClipCache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private static readonly HashSet<string> AssetLoads = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<float>> WaitingSoundVolumes = new Dictionary<string, List<float>>(StringComparer.Ordinal);
        private static AudioConfigEnvelope? _config;
        private static AudioSource? _alertSource;
        private static AudioSource? _ttsSource;
        private static AudioClip? _defaultPing;
        private static bool _feedBaseline;
        private static bool _configRequestInFlight;
        private static float _nextConfigRefreshAt;
        private static DateTime _nextSpeechAtUtc = DateTime.MinValue;
        private static bool _ttsPreviewBaseline;
        private static string _lastTtsPreviewId = "";
        private static bool _soundPreviewBaseline;
        private static string _lastSoundPreviewId = "";
        private static float _nextFeedWarningAt;

        #pragma warning disable CS0649 // Json.NET populates these DTO fields by reflection.
        [Serializable] private sealed class FeedEnvelope { public FeedMessage[]? messages; }
        [Serializable] private sealed class FeedMessage
        {
            public string id = "";
            public string provider = "";
            public string senderName = "";
            public string displayName = "";
            public string text = "";
            public string? eventKind;
        }
        [Serializable] private sealed class AudioConfigEnvelope
        {
            public AudioConfig? config;
            public AudioAsset[]? assets;
            public string? tier;
            public bool hasTtsPass;
            public bool moduleEnabled = true;
            public string? deviceTtsPreviewId;
            public string? deviceSoundPreviewId;
            public string deviceSoundPreviewProvider = "default";
            public string? deviceSoundPreviewEventKind;
        }
        [Serializable] private sealed class AudioConfig
        {
            public AudioProfile? defaults;
            public AudioPlatformOverrides? platformOverrides;
        }
        [Serializable] private sealed class AudioPlatformOverrides
        {
            public AudioProfile? twitch;
            public AudioProfile? youtube;
            public AudioProfile? tiktok;
        }
        [Serializable] private sealed class AudioProfile
        {
            public TtsSettings? tts;
            public SoundSettings? soundAlerts;
        }
        [Serializable] private sealed class TtsSettings
        {
            public bool enabled;
            public bool speakChat;
            public bool speakEvents;
            public string language = "en-US";
            public string voice = "default";
            public float rate = 1f;
            public float pitch = 1f;
            public float volume = 0.8f;
            public int maxChars = 160;
            public int cooldownMs = 1800;
            public string[]? blockedWords;
        }
        [Serializable] private sealed class SoundSettings
        {
            public bool enabled;
            public float volume = 0.8f;
            public EventSounds? events;
        }
        [Serializable] private sealed class EventSounds
        {
            public SoundMapping? follow;
            public SoundMapping? subscription;
            public SoundMapping? gift;
            public SoundMapping? bits;
            public SoundMapping? super_chat;
            public SoundMapping? super_sticker;
            public SoundMapping? raid;
            public SoundMapping? like;
            public SoundMapping? share;
            public SoundMapping? member_join;
            public SoundMapping? donation;
        }
        [Serializable] private sealed class SoundMapping
        {
            public bool enabled;
            public string? assetId;
            public float volume = 1f;
        }
        [Serializable] private sealed class AudioAsset
        {
            public string id = "";
            public string name = "";
        }
        [Serializable] private sealed class AudioBinaryEnvelope
        {
            public string? contentBase64;
        }
        #pragma warning restore CS0649

        internal static void Update()
        {
            // Create sources before draining completed callbacks, so initial
            // previews and first live events cannot be discarded while null.
            if (_alertSource == null) _alertSource = CreateAudioSource("RiftPulse Event Audio");
            if (_ttsSource == null) _ttsSource = CreateAudioSource("RiftPulse Text To Speech");

            while (PendingMainThread.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception exception) { Debug.LogWarning("[RiftPulse] Audio callback failed: " + exception.Message); }
            }

            if (Time.realtimeSinceStartup >= _nextConfigRefreshAt && !_configRequestInFlight)
                _ = RefreshConfigAsync();
        }

        internal static void ProcessFeed(string json)
        {
            FeedEnvelope? feed;
            try
            {
                // Newtonsoft handles the full device-feed payload consistently;
                // Unity JsonUtility silently drops unsupported nested payloads.
                feed = JsonConvert.DeserializeObject<FeedEnvelope>(json);
            }
            catch (Exception exception)
            {
                if (Time.realtimeSinceStartup >= _nextFeedWarningAt)
                {
                    _nextFeedWarningAt = Time.realtimeSinceStartup + 15f;
                    Debug.LogWarning("[RiftPulse] PCVR audio could not parse the device feed: " + exception.Message);
                }
                return;
            }

            if (feed?.messages == null)
            {
                if (Time.realtimeSinceStartup >= _nextFeedWarningAt)
                {
                    _nextFeedWarningAt = Time.realtimeSinceStartup + 15f;
                    Debug.LogWarning("[RiftPulse] PCVR audio feed did not contain a messages array.");
                }
                return;
            }

            // The first poll is a baseline. Never replay old messages when a mod
            // starts, a panel is recreated, or a user changes chat appearance.
            if (!_feedBaseline)
            {
                foreach (var message in feed.messages)
                {
                    if (message == null) continue;
                    RememberMessage(message.id);
                }
                _feedBaseline = true;
                Debug.Log("[RiftPulse] PCVR audio feed baseline established (" + feed.messages.Length + " existing messages).");
                return;
            }

            // The API returns newest-first; process the new arrivals oldest-first.
            var processed = 0;
            foreach (var message in feed.messages.Reverse())
            {
                if (message == null || string.IsNullOrWhiteSpace(message.id) || SeenFeedIds.Contains(message.id)) continue;
                RememberMessage(message.id);
                processed++;
                if (_config?.config?.defaults == null)
                {
                    if (WaitingForConfig.Count >= 32) WaitingForConfig.Dequeue();
                    WaitingForConfig.Enqueue(message);
                }
                else ProcessNewMessage(message);
            }

            if (processed > 0)
                Debug.Log("[RiftPulse] PCVR audio received " + processed + " new feed message(s).");
        }

        private static void RememberMessage(string? id)
        {
            if (id is null) return;
            var messageId = id.Trim();
            if (messageId.Length == 0 || !SeenFeedIds.Add(messageId)) return;
            SeenFeedOrder.Enqueue(messageId);
            while (SeenFeedOrder.Count > 400)
                SeenFeedIds.Remove(SeenFeedOrder.Dequeue());
        }

        private static async Task RefreshConfigAsync()
        {
            _configRequestInFlight = true;
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, ConfigUrl))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue(
                        "Bearer", RiftPulsePairingViewController.DeviceCredential);
                    using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var status = (int)response.StatusCode;
                            var retryDelay = response.StatusCode == System.Net.HttpStatusCode.Unauthorized ? 10f : 30f;
                            PendingMainThread.Enqueue(() => {
                                _configRequestInFlight = false;
                                _nextConfigRefreshAt = Time.realtimeSinceStartup + retryDelay;
                                Debug.LogWarning("[RiftPulse] PCVR audio config request returned HTTP " + status + ".");
                            });
                            return;
                        }
                        var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        PendingMainThread.Enqueue(() => ApplyConfig(json));
                    }
                }
            }
            catch (Exception exception)
            {
                PendingMainThread.Enqueue(() => {
                    _configRequestInFlight = false;
                    _nextConfigRefreshAt = Time.realtimeSinceStartup + 30f;
                    Debug.LogWarning("[RiftPulse] PCVR audio config request failed: " + exception.Message);
                });
            }
        }

        private static void ApplyConfig(string json)
        {
            try
            {
                _config = JsonConvert.DeserializeObject<AudioConfigEnvelope>(json);
            }
            catch (Exception exception)
            {
                _config = null;
                Debug.LogWarning("[RiftPulse] PCVR audio config could not be parsed: " + exception.Message);
            }
            if (_config?.config?.defaults == null)
                Debug.LogWarning("[RiftPulse] PCVR audio config loaded without a defaults profile.");
            else
                Debug.Log("[RiftPulse] PCVR audio config ready; moduleEnabled=" + _config.moduleEnabled +
                    ", TTS=" + (_config.config.defaults.tts?.enabled ?? false) +
                    ", soundAlerts=" + (_config.config.defaults.soundAlerts?.enabled ?? false) +
                    ", assets=" + (_config.assets?.Length ?? 0) + ".");
            _configRequestInFlight = false;
            _nextConfigRefreshAt = Time.realtimeSinceStartup + 5f;

            var plan = _config?.tier == "premium" ? "ACCOUNT PLAN: RIFTPULSE PREMIUM"
                : _config?.hasTtsPass == true ? "ACCOUNT PLAN: 24H TTS PASS"
                : _config?.tier == "free" ? "ACCOUNT PLAN: FREE" : "ACCOUNT PLAN: CHECKING";
            RiftPulseFlowCoordinator.UpdateAccountPlanStatus(plan);            // The dashboard only queues a preview ID. The paired game detects a
            // newly requested ID and synthesizes the preview through game audio.
            var previewId = _config?.deviceTtsPreviewId ?? "";
            if (!_ttsPreviewBaseline)
            {
                _ttsPreviewBaseline = true;
                _lastTtsPreviewId = previewId;
            }
            else if (!string.IsNullOrWhiteSpace(previewId) &&
                     !string.Equals(previewId, _lastTtsPreviewId, StringComparison.Ordinal))
            {
                _lastTtsPreviewId = previewId;
                if (_config?.moduleEnabled != false && _config?.config?.defaults?.tts?.enabled == true)
                    TestTtsPreview();
            }

            var soundPreviewId = _config?.deviceSoundPreviewId ?? "";
            if (!_soundPreviewBaseline)
            {
                _soundPreviewBaseline = true;
                _lastSoundPreviewId = soundPreviewId;
            }
            else if (!string.IsNullOrWhiteSpace(soundPreviewId) &&
                     !string.Equals(soundPreviewId, _lastSoundPreviewId, StringComparison.Ordinal))
            {
                _lastSoundPreviewId = soundPreviewId;
                PlaySoundPreview(_config?.deviceSoundPreviewProvider ?? "default", _config?.deviceSoundPreviewEventKind ?? "");
            }
            if (_config?.config?.defaults != null)
            {
                while (WaitingForConfig.Count > 0)
                    ProcessNewMessage(WaitingForConfig.Dequeue());
            }
        }

        private static AudioProfile? GetProfile(string provider)
        {
            var defaults = _config?.config?.defaults;
            if (defaults == null) return null;
            var overrides = _config?.config?.platformOverrides;
            var providerOverride = provider == "twitch" ? overrides?.twitch
                : provider == "youtube" ? overrides?.youtube
                : provider == "tiktok" ? overrides?.tiktok : null;
            if (providerOverride == null) return defaults;
            return new AudioProfile {
                tts = providerOverride.tts ?? defaults.tts,
                soundAlerts = providerOverride.soundAlerts ?? defaults.soundAlerts,
            };
        }

        private static void ProcessNewMessage(FeedMessage message)
        {
            if (_config?.moduleEnabled == false) return;
            var profile = GetProfile(message.provider);
            if (profile == null) return;
            var eventKind = message.eventKind ?? "";
            var isEvent = !string.IsNullOrEmpty(eventKind);

            // Speak chat and event messages locally through Beat Saber's audio
            // output. The website can keep its browser preview, but PCVR must not
            // silently skip local speech.
            var tts = profile.tts;
            if (tts != null && tts.enabled &&
                ((isEvent && tts.speakEvents) || (!isEvent && tts.speakChat)))
            {
                QueueSpeech(message, tts, isEvent);
            }

            if (!isEvent) return;
            var sounds = profile.soundAlerts;
            if (sounds == null || !sounds.enabled || sounds.events == null) return;
            var mapping = GetMapping(sounds.events, eventKind);
            if (mapping == null || !mapping.enabled) return;

            var volume = Mathf.Clamp01(sounds.volume) * Mathf.Clamp01(mapping.volume);
            if (string.IsNullOrWhiteSpace(mapping.assetId)) return;
            PlayOrLoadSound(mapping.assetId!, volume);
        }

        private static SoundMapping? GetMapping(EventSounds? events, string eventKind)
        {
            if (events == null) return null;
            switch (eventKind)
            {
                case "follow": return events.follow;
                case "subscription": return events.subscription;
                case "gift": return events.gift;
                case "bits": return events.bits;
                case "super_chat": return events.super_chat;
                case "super_sticker": return events.super_sticker;
                case "raid": return events.raid;
                case "like": return events.like;
                case "share": return events.share;
                case "member_join": return events.member_join;
                case "donation": return events.donation;
                default: return null;
            }
        }

        private static void QueueSpeech(FeedMessage message, TtsSettings settings, bool isEvent)
        {
            var now = DateTime.UtcNow;
            if (now < _nextSpeechAtUtc) return;
            _nextSpeechAtUtc = now.AddMilliseconds(Mathf.Clamp(settings.cooldownMs, 500, 15000));

            var senderValue = string.IsNullOrWhiteSpace(message.displayName) ? message.senderName : message.displayName;
            var sender = string.IsNullOrWhiteSpace(senderValue) ? "Viewer" : senderValue.Trim();
            var text = Regex.Replace(message.text ?? "", "<[^>]+>", " ");
            text = Regex.Replace(text, "\\s+", " ").Trim();
            if (text.Length == 0) return;

            if (settings.blockedWords != null)
            {
                foreach (var blocked in settings.blockedWords)
                {
                    if (string.IsNullOrWhiteSpace(blocked)) continue;
                    if (Regex.IsMatch(text, @"\b" + Regex.Escape(blocked.Trim()) + @"\b", RegexOptions.IgnoreCase))
                        return;
                }
            }

            var spoken = isEvent ? sender + " " + text : sender + " says " + text;
            var maxChars = Mathf.Clamp(settings.maxChars, 40, 240);
            if (spoken.Length > maxChars) spoken = spoken.Substring(0, maxChars).TrimEnd() + "…";
            var rate = Mathf.Clamp(settings.rate, 0.5f, 2f);
            var pitch = Mathf.Clamp(settings.pitch, 0.5f, 2f);
            var volume = Mathf.Clamp01(settings.volume);
            var voice = settings.voice ?? "default";
            var speechRate = Math.Max(-10, Math.Min(10, (int)Math.Round((rate - 1f) * 8f)));

            _ = Task.Run(() =>
            {
                try
                {
                    byte[] wave;
                    using (var synthesizer = new SpeechSynthesizer())
                    using (var stream = new MemoryStream())
                    {
                        synthesizer.Rate = speechRate;
                        synthesizer.Volume = 100;
                        if (!string.IsNullOrWhiteSpace(voice) && !string.Equals(voice, "default", StringComparison.OrdinalIgnoreCase))
                        {
                            try { synthesizer.SelectVoice(voice); } catch { /* retain the installed default voice */ }
                        }
                        synthesizer.SetOutputToWaveStream(stream);
                        synthesizer.Speak(spoken);
                        wave = stream.ToArray();
                    }
                    PendingMainThread.Enqueue(() => PlayWave(wave, _ttsSource, volume, pitch, "RiftPulse TTS"));
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[RiftPulse] Local TTS could not synthesize this message: " + exception.Message);
                }
            });
        }

        private static AudioSource CreateAudioSource(string objectName)
        {
            var host = new GameObject(objectName);
            UnityEngine.Object.DontDestroyOnLoad(host);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.volume = 1f;
            return source;
        }

        private static void PlayDefaultPing(float volume)
        {
            if (_defaultPing == null)
            {
                const int sampleRate = 24000;
                const int count = 3600;
                var samples = new float[count];
                for (var i = 0; i < count; i++)
                {
                    var t = i / (float)sampleRate;
                    var envelope = Mathf.Min(1f, i / 120f) * Mathf.Clamp01((count - i) / 500f);
                    var frequency = i < count / 2 ? 880f : 1320f;
                    samples[i] = Mathf.Sin(2f * Mathf.PI * frequency * t) * envelope * 0.20f;
                }
                _defaultPing = AudioClip.Create("RiftPulse Default Ping", count, 1, sampleRate, false);
                _defaultPing.SetData(samples, 0);
            }
            if (_alertSource != null && _defaultPing != null)
                _alertSource.PlayOneShot(_defaultPing, Mathf.Clamp01(volume));
        }

        private static string AssetPath(string assetId) =>
            RiftPulsePcvrPaths.GetPath("audio-" + assetId + ".wav");

        private static void PlayAlertClip(AudioClip clip, float volume)
        {
            if (_alertSource == null || clip == null) return;
            _alertSource.Stop();
            _alertSource.clip = clip;
            _alertSource.volume = Mathf.Clamp01(volume);
            _alertSource.pitch = 1f;
            _alertSource.Play();
        }
        private static void PlayOrLoadSound(string assetId, float volume)
        {
            if (ClipCache.TryGetValue(assetId, out var cached) && cached != null)
            {
                PlayAlertClip(cached, volume);
                return;
            }

            var localPath = AssetPath(assetId);
            if (File.Exists(localPath))
            {
                try
                {
                    var localClip = DecodeWave(File.ReadAllBytes(localPath), "RiftPulse " + assetId);
                    if (localClip != null)
                    {
                        ClipCache[assetId] = localClip;
                        PlayAlertClip(localClip, volume);
                        return;
                    }
                }
                catch { }
            }

            if (!WaitingSoundVolumes.TryGetValue(assetId, out var waiting))
            {
                waiting = new List<float>();
                WaitingSoundVolumes[assetId] = waiting;
            }
            if (waiting.Count >= 4) return;
            waiting.Add(Mathf.Clamp01(volume));
            if (AssetLoads.Contains(assetId)) return;
            AssetLoads.Add(assetId);
            _ = DownloadAssetAsync(assetId, localPath);
        }

        private static async Task DownloadAssetAsync(string assetId, string localPath)
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, AssetUrl + Uri.EscapeDataString(assetId) + "?encoding=base64"))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue(
                        "Bearer", RiftPulsePairingViewController.DeviceCredential);
                    using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Audio download returned HTTP " + (int)response.StatusCode);
                        var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var envelope = JsonConvert.DeserializeObject<AudioBinaryEnvelope>(json);
                        var contentBase64 = envelope?.contentBase64;
                        if (string.IsNullOrWhiteSpace(contentBase64)) throw new InvalidDataException("The sound file response was empty.");
                        var bytes = Convert.FromBase64String(contentBase64);
                        if (bytes.Length > 10 * 1024 * 1024) throw new InvalidDataException("The sound file exceeded the local playback limit.");
                        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
                        File.WriteAllBytes(localPath, bytes);
                        PendingMainThread.Enqueue(() =>
                        {
                            AssetLoads.Remove(assetId);
                            var clip = DecodeWave(bytes, "RiftPulse " + assetId);
                            if (clip != null)
                            {
                                ClipCache[assetId] = clip;
                                if (WaitingSoundVolumes.TryGetValue(assetId, out var volumes))
                                {
                                    foreach (var volume in volumes)
                                        if (_alertSource != null) _alertSource.PlayOneShot(clip, Mathf.Clamp01(volume));
                                }
                            }
                            WaitingSoundVolumes.Remove(assetId);
                        });
                    }
                }
            }
            catch (Exception exception)
            {
                PendingMainThread.Enqueue(() =>
                {
                    AssetLoads.Remove(assetId);
                    WaitingSoundVolumes.Remove(assetId);
                    Debug.LogWarning("[RiftPulse] Could not load a custom sound: " + exception.Message);
                });
            }
        }

        private static void PlayWave(byte[] bytes, AudioSource? source, float volume, float pitch, string name)
        {
            if (source == null) return;
            var clip = DecodeWave(bytes, name);
            if (clip == null) return;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            source.PlayOneShot(clip, Mathf.Clamp01(volume));
            UnityEngine.Object.Destroy(clip, clip.length + 1f);
        }

        private static AudioClip? DecodeWave(byte[] bytes, string name)
        {
            if (bytes == null || bytes.Length < 44 || bytes.Length > 10 * 1024 * 1024) return null;
            if (ReadAscii(bytes, 0, 4) != "RIFF" || ReadAscii(bytes, 8, 4) != "WAVE") return null;
            var format = 0;
            var channels = 0;
            var sampleRate = 0;
            var bits = 0;
            var dataOffset = -1;
            var dataLength = 0;
            var offset = 12;
            while (offset + 8 <= bytes.Length)
            {
                var chunk = ReadAscii(bytes, offset, 4);
                var size = BitConverter.ToInt32(bytes, offset + 4);
                var start = offset + 8;
                if (size < 0 || size > bytes.Length - start) return null;
                if (chunk == "fmt ")
                {
                    if (size < 16) return null;
                    format = BitConverter.ToInt16(bytes, start);
                    channels = BitConverter.ToInt16(bytes, start + 2);
                    sampleRate = BitConverter.ToInt32(bytes, start + 4);
                    bits = BitConverter.ToInt16(bytes, start + 14);
                }
                else if (chunk == "data")
                {
                    dataOffset = start;
                    dataLength = size;
                }
                offset = start + size + (size & 1);
            }
            if (format != 1 || (channels != 1 && channels != 2) || bits != 16
                || sampleRate < 8000 || sampleRate > 48000 || dataOffset < 0
                || dataLength < 2 || dataLength % (channels * 2) != 0) return null;
            var sampleCount = dataLength / 2;
            var frameCount = sampleCount / channels;
            if (frameCount < 1 || frameCount > sampleRate * 15) return null;
            var samples = new float[sampleCount];
            for (var i = 0; i < sampleCount; i++)
                samples[i] = BitConverter.ToInt16(bytes, dataOffset + i * 2) / 32768f;
            var clip = AudioClip.Create(name, frameCount, channels, sampleRate, false);
            if (clip == null || !clip.SetData(samples, 0))
            {
                if (clip != null) UnityEngine.Object.Destroy(clip);
                return null;
            }
            return clip;
        }



        internal static bool TtsEnabled => _config?.config?.defaults?.tts?.enabled ?? false;
        internal static bool SoundAlertsEnabled => _config?.config?.defaults?.soundAlerts?.enabled ?? false;
        internal static float TtsRate => _config?.config?.defaults?.tts?.rate ?? 1f;
        internal static float TtsPitch => _config?.config?.defaults?.tts?.pitch ?? 1f;
        internal static float TtsVolume => _config?.config?.defaults?.tts?.volume ?? 0.8f;
        internal static float SoundMasterVolume => _config?.config?.defaults?.soundAlerts?.volume ?? 0.8f;
        internal static float SoundEventVolume(string eventKind) =>
            Mathf.Clamp01(GetMapping(_config?.config?.defaults?.soundAlerts?.events, eventKind)?.volume ?? 1f);

        internal static void RefreshNow()
        {
            _nextConfigRefreshAt = 0f;
            if (!_configRequestInFlight) _ = RefreshConfigAsync();
        }

        internal static void TestTtsPreview()
        {
            var settings = _config?.config?.defaults?.tts ?? new TtsSettings();
            const string spoken = "This is a RiftPulse TTS preview";
            var rate = Mathf.Clamp(settings.rate, 0.5f, 2f);
            var pitch = Mathf.Clamp(settings.pitch, 0.5f, 2f);
            var volume = Mathf.Clamp01(settings.volume);
            var voice = settings.voice ?? "default";
            var speechRate = Math.Max(-10, Math.Min(10, (int)Math.Round((rate - 1f) * 8f)));

            // The preview is synthesized and played by Beat Saber itself. It
            // does not require the website dashboard to remain open.
            _ = Task.Run(() =>
            {
                try
                {
                    byte[] wave;
                    using (var synthesizer = new SpeechSynthesizer())
                    using (var stream = new MemoryStream())
                    {
                        synthesizer.Rate = speechRate;
                        synthesizer.Volume = 100;
                        if (!string.IsNullOrWhiteSpace(voice) &&
                            !string.Equals(voice, "default", StringComparison.OrdinalIgnoreCase))
                        {
                            try { synthesizer.SelectVoice(voice); } catch { }
                        }
                        synthesizer.SetOutputToWaveStream(stream);
                        synthesizer.Speak(spoken);
                        wave = stream.ToArray();
                    }
                    PendingMainThread.Enqueue(() =>
                    {
                        if (_ttsSource == null) _ttsSource = CreateAudioSource("RiftPulse Text To Speech");
                        PlayWave(wave, _ttsSource, volume, pitch, "RiftPulse TTS Preview");
                    });
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[RiftPulse] Could not synthesize the in-game TTS preview: " + exception.Message);
                }
            });
        }

        private static void PlaySoundPreview(string provider, string eventKind)
        {
            if (_config?.moduleEnabled == false || string.IsNullOrWhiteSpace(eventKind)) return;
            var profile = GetProfile(provider);
            var sounds = profile?.soundAlerts;
            if (sounds == null || sounds.events == null) return;
            var mapping = GetMapping(sounds.events, eventKind);
            if (mapping == null || string.IsNullOrWhiteSpace(mapping.assetId)) return;
            PlayOrLoadSound(mapping.assetId!, Mathf.Clamp01(sounds.volume) * Mathf.Clamp01(mapping.volume));
        }
        internal static void TestSoundPreview(string eventKind)
        {
            if (_config?.moduleEnabled == false) return;
            var sounds = _config?.config?.defaults?.soundAlerts;
            if (sounds == null || !sounds.enabled || sounds.events == null) return;
            var mapping = GetMapping(sounds.events, eventKind);
            if (mapping == null || !mapping.enabled || string.IsNullOrWhiteSpace(mapping.assetId)) return;
            PlayOrLoadSound(mapping.assetId!, Mathf.Clamp01(sounds.volume) * Mathf.Clamp01(mapping.volume));
        }

        internal static async Task SetFeatureEnabledAsync(string feature, bool enabled)
        {
            if (feature != "tts" && feature != "soundAlerts") return;
            using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), ConfigUrl))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer", RiftPulsePairingViewController.DeviceCredential);
                request.Content = new StringContent(
                    "{\"feature\":\"" + feature + "\",\"enabled\":" + (enabled ? "true" : "false") + "}",
                    System.Text.Encoding.UTF8, "application/json");
                using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Audio setting update failed (HTTP " + (int)response.StatusCode + ").");
                }
            }
            RefreshNow();
        }

        internal static async Task SetNumericSettingAsync(string feature, string field, float value, string? eventKind = null)
        {
            var allowed = feature == "tts"
                ? field == "rate" || field == "pitch" || field == "volume"
                : feature == "soundAlerts" && field == "volume";
            if (!allowed || float.IsNaN(value) || float.IsInfinity(value)) return;
            value = Mathf.Clamp(value, 0f, 2f);
            var body = "{\"feature\":\"" + feature + "\",\"settings\":{\"" + field + "\":" +
                value.ToString("R", CultureInfo.InvariantCulture) + "}" +
                (string.IsNullOrWhiteSpace(eventKind) ? "" : ",\"event\":\"" + eventKind + "\"") + "}";
            using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), ConfigUrl))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", RiftPulsePairingViewController.DeviceCredential);
                request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
                using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Audio setting update failed (HTTP " + (int)response.StatusCode + ").");
                }
            }
            RefreshNow();
        }

        internal static async Task DownloadAllSoundsAsync()
        {
            var assets = _config?.assets;
            if (assets == null || assets.Length == 0) return;
            foreach (var asset in assets)
            {
                if (string.IsNullOrWhiteSpace(asset.id) || ClipCache.ContainsKey(asset.id) || AssetLoads.Contains(asset.id)) continue;
                await DownloadAssetForPreloadAsync(asset.id).ConfigureAwait(false);
            }
        }

        private static async Task DownloadAssetForPreloadAsync(string assetId)
        {
            var localPath = AssetPath(assetId);
            if (File.Exists(localPath))
            {
                try
                {
                    var clip = DecodeWave(File.ReadAllBytes(localPath), "RiftPulse " + assetId);
                    if (clip != null)
                    {
                        PendingMainThread.Enqueue(() => ClipCache[assetId] = clip);
                        return;
                    }
                }
                catch { }
            }
            using (var request = new HttpRequestMessage(HttpMethod.Get, AssetUrl + Uri.EscapeDataString(assetId) + "?encoding=base64"))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer", RiftPulsePairingViewController.DeviceCredential);
                using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Sound download failed (HTTP " + (int)response.StatusCode + ").");
                    var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var envelope = JsonConvert.DeserializeObject<AudioBinaryEnvelope>(json);
                    var contentBase64 = envelope?.contentBase64;
                    if (string.IsNullOrWhiteSpace(contentBase64)) return;
                    var bytes = System.Convert.FromBase64String(contentBase64);
                    Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
                    File.WriteAllBytes(localPath, bytes);
                    PendingMainThread.Enqueue(() =>
                    {
                        var clip = DecodeWave(bytes, "RiftPulse " + assetId);
                        if (clip != null) ClipCache[assetId] = clip;
                    });
                }
            }
        }

        private static string ReadAscii(byte[] bytes, int offset, int count)
        {
            return System.Text.Encoding.ASCII.GetString(bytes, offset, count);
        }
    }
}
