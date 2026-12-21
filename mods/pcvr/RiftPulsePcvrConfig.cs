using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using BeatSaberMarkupLanguage;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RiftPulse.Pcvr
{
    internal static class RiftPulsePcvrDefaults
    {
        // BeatSaberPlus Chat reference preset for the menu and gameplay scenes.
        internal static readonly Vector3 MenuChatPosition = new Vector3(0f, 4.1f, 3.5f);
        internal static readonly Vector3 MenuChatRotation = new Vector3(325f, 0f, 0f);
        internal static readonly Vector3 PlayingChatPosition = new Vector3(0f, 4.2f, 5.8f);
        internal static readonly Vector3 PlayingChatRotation = new Vector3(325f, 0f, 0f);

        // BSR preset captured from the user's confirmed right-side lobby placement.
        // Position and orientation are relative to the captured XR-origin basis.
        internal static readonly Vector3 BsrPanelPosition = new Vector3(3.04541945f, 1.92852068f, 0.3f);
        internal static readonly Vector3 BsrPanelRotation = new Vector3(0f, 180f, 0f);
        internal static readonly Quaternion BsrPanelRotationOffset =
            new Quaternion(0.0215076f, -0.7923152f, 0.024636833f, 0.609234869f);
        internal const float BsrPanelWidth = 180f;
        internal const float BsrPanelHeight = 112f;
    }

    /// <summary>
    /// Floating screens must not capture the temporary menu camera pose while
    /// Beat Saber is still initializing its XR tracking origin. Both panels use
    /// this shared gate so their first placement is based on the same settled rig.
    /// </summary>
    /// <summary>
    /// BSML 1.12.5 creates its Zenject container during main-menu installation.
    /// FloatingScreen injects its VR components through that container. Check
    /// the backing field quietly so early startup does not emit the BSML warning.
    /// </summary>
    internal static class RiftPulseBsmlReadiness
    {
        private static readonly FieldInfo? ContainerField =
            typeof(BeatSaberUI).GetField("diContainer", BindingFlags.NonPublic | BindingFlags.Static);

        internal static bool IsReady
        {
            get
            {
                try { return ContainerField != null && ContainerField.GetValue(null) != null; }
                catch { return false; }
            }
        }
    }
    /// <summary>
    /// Floating screens must not capture the temporary menu camera pose while
    /// Beat Saber is still initializing its XR tracking origin. Both panels use
    /// this shared gate so their first placement is based on the same settled rig.
    /// </summary>
    internal static class RiftPulsePcvrPlacementReadiness
    {
        private static Transform? _candidateOrigin;
        private static Vector3 _lastOriginPosition;
        private static Quaternion _lastOriginRotation;
        private static Vector3 _lastCameraPosition;
        private static Quaternion _lastCameraRotation;
        private static float _stableSince = -1f;
        private const float RequiredStableSeconds = 1.0f;
        private const float PositionTolerance = 0.015f;
        private const float CameraPositionTolerance = 0.05f;
        private const float RotationToleranceDegrees = 0.75f;
        private const float CameraRotationToleranceDegrees = 3.0f;

        internal static bool TryGetReadyCamera(out Camera camera)
        {
            camera = Camera.main;
            if (camera == null || !camera.isActiveAndEnabled || !camera.gameObject.activeInHierarchy)
            {
                Reset();
                return false;
            }

            var cameraTransform = camera.transform;
            var origin = cameraTransform.root != null ? cameraTransform.root : cameraTransform;
            if (origin == null)
            {
                Reset();
                return false;
            }

            var originPosition = origin.position;
            var originRotation = origin.rotation;
            var cameraPosition = cameraTransform.position;
            var cameraRotation = cameraTransform.rotation;
            if (_candidateOrigin != origin ||
                Vector3.Distance(originPosition, _lastOriginPosition) > PositionTolerance ||
                Quaternion.Angle(originRotation, _lastOriginRotation) > RotationToleranceDegrees ||
                Vector3.Distance(cameraPosition, _lastCameraPosition) > CameraPositionTolerance ||
                Quaternion.Angle(cameraRotation, _lastCameraRotation) > CameraRotationToleranceDegrees)
            {
                _candidateOrigin = origin;
                _lastOriginPosition = originPosition;
                _lastOriginRotation = originRotation;
                _lastCameraPosition = cameraPosition;
                _lastCameraRotation = cameraRotation;
                _stableSince = Time.realtimeSinceStartup;
                return false;
            }

            return _stableSince >= 0f &&
                Time.realtimeSinceStartup - _stableSince >= RequiredStableSeconds;
        }

        internal static void Reset()
        {
            _candidateOrigin = null;
            _lastOriginPosition = Vector3.zero;
            _lastOriginRotation = Quaternion.identity;
            _lastCameraPosition = Vector3.zero;
            _lastCameraRotation = Quaternion.identity;
            _stableSince = -1f;
        }
    }

    [Serializable]
    internal sealed class RiftPulsePcvrConfigData
    {
        public int version = 8;
        public RiftPulseChatConfig chat = new RiftPulseChatConfig();

        // BSR and module state remain independent from the chat profile.
        public RiftPulsePanelConfig bsrLobby = new RiftPulsePanelConfig();
        public RiftPulsePanelConfig bsrInGame = new RiftPulsePanelConfig();
        public RiftPulseBsrSettings bsr = new RiftPulseBsrSettings();
        public RiftPulseModuleConfig modules = new RiftPulseModuleConfig();

        // Read-only migration fields from PCVR 0.4.12 and earlier. These are
        // accepted on load but deliberately omitted from new config.json files.
        public RiftPulsePanelConfig chatLobby = new RiftPulsePanelConfig();
        public RiftPulsePanelConfig chatInGame = new RiftPulsePanelConfig();
        public bool ShouldSerializechatLobby() => false;
        public bool ShouldSerializechatInGame() => false;
    }

    [Serializable]
    internal sealed class RiftPulseChatConfig
    {
        // Public chat-module contract. These names intentionally match the
        // RiftPulse settings schema used by the mod and its companion tools.
        public bool Enabled = true;
        public Vector2 ChatSize = new Vector2(120f, 140f);
        public bool ReverseChatOrder;
        public bool PlatformOriginColor = true;
        public float FontSize = 3.4f;
        public bool AlignWithFloor = true;
        public bool ShowLockIcon = true;
        public bool FollowEnvironementRotation = true;
        public bool ShowViewerCount = true;
        public bool ShowFollowEvents = true;
        public bool ShowSubscriptionEvents = true;
        public bool ShowBitsCheeringEvents = true;
        public bool ShowChannelPointsEvent = true;
        public bool FilterViewersCommands;
        public bool FilterBroadcasterCommands;
        public Color BackgroundColor = new Color(0f, 0f, 0f, 0.9f);
        public Color HighlightColor = new Color(0.57f, 0.28f, 1f, 0.12f);
        public Color TextColor = Color.white;
        public Color PingColor = new Color(0.9f, 0f, 0f, 0.36f);
        public Vector3 MenuChatPosition = RiftPulsePcvrDefaults.MenuChatPosition;
        public Vector3 MenuChatRotation = RiftPulsePcvrDefaults.MenuChatRotation;
        public Vector3 PlayingChatPosition = RiftPulsePcvrDefaults.PlayingChatPosition;
        public Vector3 PlayingChatRotation = RiftPulsePcvrDefaults.PlayingChatRotation;
        public List<string> ModerationKeys = new List<string> { "/host", "/unban", "/untimeout", "!bsr" };

        // RiftPulse extensions that are used by the current renderer.
        public float ChatPadding = 5f;
        public int NameColorMode;
        public Color TwitchColor = new Color(0.66f, 0.28f, 1f, 1f);
        public Color TikTokColor = new Color(0.96f, 0.97f, 1f, 1f);
        public Color YouTubeColor = new Color(1f, 0.20f, 0.20f, 1f);
        public Quaternion MenuChatRotationOffset = Quaternion.identity;
        public Quaternion PlayingChatRotationOffset = Quaternion.identity;
        public bool MenuChatHasSavedRotationOffset;
        public bool PlayingChatHasSavedRotationOffset;

        // Legacy nested fields are read to preserve existing 0.4.13 settings.
        // Their C# names are deliberately distinct from the new PascalCase
        // contract because CLR reflection cannot safely expose case-only duplicates.
        #pragma warning disable CS0649 // Json.NET populates these migration fields by name.
        [JsonProperty("initialized")] public bool LegacyInitialized;
        [JsonProperty("textSize")] public float LegacyTextSize = 3.5f;
        [JsonProperty("padding")] public float LegacyPadding = 5f;
        [JsonProperty("nameColorMode")] public int LegacyNameColorMode;
        [JsonProperty("twitchColor")] public Color LegacyTwitchColor = new Color(0.66f, 0.28f, 1f, 1f);
        [JsonProperty("tiktokColor")] public Color LegacyTikTokColor = new Color(0.96f, 0.97f, 1f, 1f);
        [JsonProperty("youtubeColor")] public Color LegacyYouTubeColor = new Color(1f, 0.20f, 0.20f, 1f);
        [JsonProperty("backgroundColor")] public Color LegacyBackgroundColor = new Color(0.008f, 0.018f, 0.036f, 0.72f);
        [JsonProperty("highlightColor")] public Color LegacyHighlightColor = new Color(0.56f, 0.22f, 0.98f, 1f);
        [JsonProperty("textColor")] public Color LegacyTextColor = new Color(0.96f, 0.97f, 1f, 1f);
        [JsonProperty("pingColor")] public Color LegacyPingColor = new Color(0.95f, 0.06f, 0.10f, 1f);
        [JsonProperty("reverseChatOrder")] public bool LegacyReverseChatOrder;
        [JsonProperty("showPlatformOriginColor")] public bool LegacyShowPlatformOriginColor = true;

        public bool ShouldSerializeLegacyInitialized() => false;
        public bool ShouldSerializeLegacyTextSize() => false;
        public bool ShouldSerializeLegacyPadding() => false;
        public bool ShouldSerializeLegacyNameColorMode() => false;
        public bool ShouldSerializeLegacyTwitchColor() => false;
        public bool ShouldSerializeLegacyTikTokColor() => false;
        public bool ShouldSerializeLegacyYouTubeColor() => false;
        public bool ShouldSerializeLegacyBackgroundColor() => false;
        public bool ShouldSerializeLegacyHighlightColor() => false;
        public bool ShouldSerializeLegacyTextColor() => false;
        public bool ShouldSerializeLegacyPingColor() => false;
        public bool ShouldSerializeLegacyReverseChatOrder() => false;
        public bool ShouldSerializeLegacyShowPlatformOriginColor() => false;
        #pragma warning restore CS0649
    }

    [Serializable]
    internal sealed class RiftPulsePanelConfig
    {
        public bool initialized;
        public Vector3 position;
        public Quaternion rotationOffset = Quaternion.identity;
        public bool hasSavedRotationOffset;
        public Vector3 rotation = new Vector3(0f, 180f, 0f);
        public float width = 116f;
        public float height = 100f;
    }

    [Serializable]
    internal sealed class RiftPulseBsrSettings
    {
        public string command = "!BSR";
        public int requesterCooldownSeconds = 30;
        public int queueLimit = 10;
    }

    [Serializable]
    internal sealed class RiftPulseModuleConfig
    {
        public bool initialized;
        public bool chat = true;
        public bool bsr = true;
        public bool audio = true;
    }

    internal sealed class RiftPulseUnityValueConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType) =>
            objectType == typeof(Color) || objectType == typeof(Vector2) || objectType == typeof(Vector3) || objectType == typeof(Quaternion);

        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
        {
            writer.WriteStartObject();
            if (value is Color color)
            {
                writer.WritePropertyName("r"); writer.WriteValue(color.r);
                writer.WritePropertyName("g"); writer.WriteValue(color.g);
                writer.WritePropertyName("b"); writer.WriteValue(color.b);
                writer.WritePropertyName("a"); writer.WriteValue(color.a);
            }
            else if (value is Vector2 size)
            {
                writer.WritePropertyName("x"); writer.WriteValue(size.x);
                writer.WritePropertyName("y"); writer.WriteValue(size.y);
            }
            else if (value is Vector3 vector)
            {
                writer.WritePropertyName("x"); writer.WriteValue(vector.x);
                writer.WritePropertyName("y"); writer.WriteValue(vector.y);
                writer.WritePropertyName("z"); writer.WriteValue(vector.z);
            }
            else if (value is Quaternion quaternion)
            {
                writer.WritePropertyName("x"); writer.WriteValue(quaternion.x);
                writer.WritePropertyName("y"); writer.WriteValue(quaternion.y);
                writer.WritePropertyName("z"); writer.WriteValue(quaternion.z);
                writer.WritePropertyName("w"); writer.WriteValue(quaternion.w);
            }
            writer.WriteEndObject();
        }

        public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null) return null;
            var values = JObject.Load(reader);
            float Read(string key, float fallback)
            {
                var token = values[key];
                return token != null && token.Type != JTokenType.Null
                    ? token.Value<float>() : fallback;
            }

            if (objectType == typeof(Color))
                return new Color(Read("r", 1f), Read("g", 1f), Read("b", 1f), Read("a", 1f));
            if (objectType == typeof(Vector2))
                return new Vector2(Read("x", 120f), Read("y", 140f));
            if (objectType == typeof(Vector3))
                return new Vector3(Read("x", 0f), Read("y", 0f), Read("z", 0f));
            if (objectType == typeof(Quaternion))
                return new Quaternion(Read("x", 0f), Read("y", 0f), Read("z", 0f), Read("w", 1f));
            return existingValue;
        }
    }

    /// <summary>
    /// Single local settings store for PCVR. Device identity and its protected
    /// credential deliberately remain separate from this non-secret config.
    /// </summary>
    internal static class RiftPulsePcvrConfigStore
    {
        private static RiftPulsePcvrConfigData _data = new RiftPulsePcvrConfigData();
        private static bool _loaded;
        private static readonly object Sync = new object();
        private static readonly JsonSerializerSettings ConfigJsonSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            Converters = { new RiftPulseUnityValueConverter() }
        };

        private static string ConfigPath => RiftPulsePcvrPaths.GetPath("config.json");

        internal static RiftPulsePcvrConfigData Data
        {
            get { EnsureLoaded(); return _data; }
        }

        internal static void EnsureLoaded()
        {
            if (_loaded) return;
            lock (Sync)
            {
                if (_loaded) return;
                _loaded = true;
                var path = ConfigPath;
                try
                {
                    if (File.Exists(path))
                    {
                        var rawConfig = File.ReadAllText(path);
                        var rawRoot = JObject.Parse(rawConfig);
                        var rawChat = rawRoot["chat"] as JObject;
                        var hasModernChatSchema = rawChat != null && rawChat.Property("Enabled") != null;
                        var parsed = JsonConvert.DeserializeObject<RiftPulsePcvrConfigData>(rawConfig, ConfigJsonSettings);
                        if (parsed != null)
                        {
                            var loadedVersion = parsed.version;
                            _data = parsed;
                            Normalize();
                            if (!hasModernChatSchema)
                                MigrateLegacyChatSchema();
                            if (!hasModernChatSchema || loadedVersion < _data.version)
                                Save();

                            // Earlier builds could write a config containing only
                            // the version field. Treat that as an empty config and
                            // import the still-preserved LocalAppData pose files.
                            var hasSavedSettings = hasModernChatSchema ||
                                _data.chat.LegacyInitialized || _data.chatLobby.initialized || _data.chatInGame.initialized ||
                                _data.bsrLobby.initialized || _data.bsrInGame.initialized || _data.modules.initialized;
                            if (!hasSavedSettings)
                            {
                                MigrateLegacyFiles();
                                Save();
                                CleanupMigratedFiles();
                            }
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[RiftPulse] Could not read config.json; attempting legacy settings migration: " + ex.Message);
                }

                _data = new RiftPulsePcvrConfigData();
                MigrateLegacyFiles();
                Save();
                CleanupMigratedFiles();
            }
        }

        private static float ClampFinite(float value, float minimum, float maximum, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) value = fallback;
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private static Vector3 NormalizeVector3(Vector3 value, Vector3 fallback,
            float minX, float maxX, float minY, float maxY, float minZ, float maxZ)
        {
            return new Vector3(
                ClampFinite(value.x, minX, maxX, fallback.x),
                ClampFinite(value.y, minY, maxY, fallback.y),
                ClampFinite(value.z, minZ, maxZ, fallback.z));
        }

        private static Quaternion NormalizeQuaternion(Quaternion value)
        {
            if (float.IsNaN(value.x) || float.IsInfinity(value.x) ||
                float.IsNaN(value.y) || float.IsInfinity(value.y) ||
                float.IsNaN(value.z) || float.IsInfinity(value.z) ||
                float.IsNaN(value.w) || float.IsInfinity(value.w))
                return Quaternion.identity;
            var magnitude = Math.Sqrt(value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w);
            if (magnitude < 0.000001) return Quaternion.identity;
            return new Quaternion((float)(value.x / magnitude), (float)(value.y / magnitude),
                (float)(value.z / magnitude), (float)(value.w / magnitude));
        }

        private static void NormalizePanel(RiftPulsePanelConfig panel, Vector3 defaultPosition,
            Vector3 defaultRotation, float defaultWidth, float defaultHeight)
        {
            if (!panel.initialized) return;
            panel.position = NormalizeVector3(panel.position, defaultPosition, -5f, 5f, -4f, 4f, 0.3f, 8f);
            panel.rotation = NormalizeVector3(panel.rotation, defaultRotation, -360f, 360f, 0f, 360f, -180f, 180f);
            panel.rotationOffset = NormalizeQuaternion(panel.rotationOffset);
            panel.width = ClampFinite(panel.width, 60f, 240f, defaultWidth);
            panel.height = ClampFinite(panel.height, 40f, 180f, defaultHeight);
        }

        private static void Normalize()
        {
            if (_data == null) _data = new RiftPulsePcvrConfigData();
            // Version 5 repairs BSR poses previously saved against a replacement
            // Camera.main during menu/game scene transitions. The old lobby and
            // gameplay coordinates are both reset once; later user adjustments
            // remain persistent and are decoded in their original XR-origin basis.
            var resetBsrDefaultsForV6 = _data.version < 6;
            var enableAudioForV8 = _data.version < 8;
            if (_data.version < 8) _data.version = 8;
            if (_data.chat == null) _data.chat = new RiftPulseChatConfig();
            if (_data.bsr == null) _data.bsr = new RiftPulseBsrSettings();
            var commandBody = new StringBuilder();
            var rawCommand = _data.bsr.command ?? "!BSR";
            foreach (var character in rawCommand)
                if (char.IsLetterOrDigit(character) || character == '-' || character == '_')
                    commandBody.Append(character);
            if (commandBody.Length > 19) commandBody.Length = 19;
            _data.bsr.command = "!" + (commandBody.Length == 0 ? "BSR" : commandBody.ToString());
            _data.bsr.requesterCooldownSeconds = Math.Max(0, Math.Min(30, _data.bsr.requesterCooldownSeconds));
            _data.bsr.queueLimit = Math.Max(1, Math.Min(10, _data.bsr.queueLimit));
            if (_data.chat.ModerationKeys == null)
                _data.chat.ModerationKeys = new List<string>();
            var normalizedModerationKeys = new List<string>();
            var seenModerationKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in _data.chat.ModerationKeys)
            {
                var normalizedKey = (key ?? string.Empty).Trim();
                if (normalizedKey.Length > 0 && seenModerationKeys.Add(normalizedKey))
                    normalizedModerationKeys.Add(normalizedKey);
            }
            if (normalizedModerationKeys.Count == 0)
                normalizedModerationKeys.AddRange(new[] { "/host", "/unban", "/untimeout", "!bsr" });
            _data.chat.ModerationKeys = normalizedModerationKeys;
            _data.chat.ChatSize = new Vector2(
                ClampFinite(_data.chat.ChatSize.x <= 0f ? 120f : _data.chat.ChatSize.x, 60f, 240f, 120f),
                ClampFinite(_data.chat.ChatSize.y <= 0f ? 140f : _data.chat.ChatSize.y, 40f, 180f, 140f));
            _data.chat.FontSize = ClampFinite(_data.chat.FontSize, 1.5f, 7f, 3.4f);
            _data.chat.ChatPadding = ClampFinite(_data.chat.ChatPadding, 0f, 18f, 5f);
            _data.chat.MenuChatPosition = NormalizeVector3(_data.chat.MenuChatPosition,
                RiftPulsePcvrDefaults.MenuChatPosition, -5f, 5f, -10f, 10f, 0.3f, 8f);
            _data.chat.PlayingChatPosition = NormalizeVector3(_data.chat.PlayingChatPosition,
                RiftPulsePcvrDefaults.PlayingChatPosition, -5f, 5f, -10f, 10f, 0.3f, 8f);
            _data.chat.MenuChatRotation = NormalizeVector3(_data.chat.MenuChatRotation,
                new Vector3(325f, 0f, 0f), -360f, 360f, 0f, 360f, -180f, 180f);
            _data.chat.PlayingChatRotation = NormalizeVector3(_data.chat.PlayingChatRotation,
                new Vector3(325f, 0f, 0f), -360f, 360f, 0f, 360f, -180f, 180f);
            _data.chat.MenuChatRotationOffset = NormalizeQuaternion(_data.chat.MenuChatRotationOffset);
            _data.chat.PlayingChatRotationOffset = NormalizeQuaternion(_data.chat.PlayingChatRotationOffset);
            NormalizePanel(_data.bsrLobby ?? (_data.bsrLobby = new RiftPulsePanelConfig()),
                RiftPulsePcvrDefaults.BsrPanelPosition, RiftPulsePcvrDefaults.BsrPanelRotation,
                RiftPulsePcvrDefaults.BsrPanelWidth, RiftPulsePcvrDefaults.BsrPanelHeight);
            NormalizePanel(_data.bsrInGame ?? (_data.bsrInGame = new RiftPulsePanelConfig()),
                RiftPulsePcvrDefaults.BsrPanelPosition, RiftPulsePcvrDefaults.BsrPanelRotation,
                RiftPulsePcvrDefaults.BsrPanelWidth, RiftPulsePcvrDefaults.BsrPanelHeight);
            if (resetBsrDefaultsForV6)
            {
                ResetBsrPlacementToDefault(_data.bsrLobby);
                ResetBsrPlacementToDefault(_data.bsrInGame);
            }
            else
            {
                MigrateBsrDefaultPreset(_data.bsrLobby);
                MigrateBsrDefaultPreset(_data.bsrInGame);
            }
            if (_data.chatLobby == null) _data.chatLobby = new RiftPulsePanelConfig();
            if (_data.chatInGame == null) _data.chatInGame = new RiftPulsePanelConfig();
            if (_data.bsrLobby == null) _data.bsrLobby = new RiftPulsePanelConfig();
            if (_data.bsrInGame == null) _data.bsrInGame = new RiftPulsePanelConfig();
            if (_data.modules == null) _data.modules = new RiftPulseModuleConfig();
            if (enableAudioForV8) _data.modules.audio = true;
        }

        private static bool IsDefaultPose(Vector3 value, Vector3 expected)
        {
            return (value - expected).sqrMagnitude < 0.0001f;
        }

        private static void ResetBsrPlacementToDefault(RiftPulsePanelConfig panel)
        {
            if (panel == null) return;
            panel.initialized = true;
            panel.position = RiftPulsePcvrDefaults.BsrPanelPosition;
            panel.rotation = RiftPulsePcvrDefaults.BsrPanelRotation;
            panel.rotationOffset = RiftPulsePcvrDefaults.BsrPanelRotationOffset;
            panel.hasSavedRotationOffset = false;
            panel.width = RiftPulsePcvrDefaults.BsrPanelWidth;
            panel.height = RiftPulsePcvrDefaults.BsrPanelHeight;
        }

        private static void MigrateBsrDefaultPreset(RiftPulsePanelConfig panel)
        {
            if (panel == null || !panel.initialized) return;
            var oldDefault = IsDefaultPose(panel.position, new Vector3(0f, 3.15f, 3.5f)) ||
                IsDefaultPose(panel.position, new Vector3(0.25f, 3.15f, 3.5f)) ||
                IsDefaultPose(panel.position, new Vector3(0f, 2.05f, 2.35f)) ||
                IsDefaultPose(panel.position, new Vector3(2.25f, 4.55f, 5.8f)) ||
                IsDefaultPose(panel.position, new Vector3(3.2f, 4.25f, 4.4f));
            var oldDefaultRotation = IsDefaultPose(panel.rotation, new Vector3(0f, 180f, 0f)) ||
                IsDefaultPose(panel.rotation, new Vector3(0f, 217f, 0f));
            // Older builds could persist the freshly-created panel as if it had
            // been dragged, leaving a short camera-relative Z offset and a large
            // saved rotation offset. Recognize that specific stale default while
            // preserving genuinely customized panel poses.
            var staleAutoPersistedDefault = panel.hasSavedRotationOffset &&
                panel.width >= 179f && panel.width <= 181f &&
                panel.height >= 111f && panel.height <= 113f &&
                panel.position.z < 1f &&
                IsDefaultPose(panel.rotation, new Vector3(0f, 217f, 0f));
            if ((!oldDefault && !staleAutoPersistedDefault) || !oldDefaultRotation) return;
            panel.position = RiftPulsePcvrDefaults.BsrPanelPosition;
            panel.rotation = RiftPulsePcvrDefaults.BsrPanelRotation;
            panel.width = RiftPulsePcvrDefaults.BsrPanelWidth;
            panel.height = RiftPulsePcvrDefaults.BsrPanelHeight;
            panel.rotationOffset = RiftPulsePcvrDefaults.BsrPanelRotationOffset;
            panel.hasSavedRotationOffset = false;
        }

        internal static RiftPulsePanelConfig GetChatPlacement(bool gameplay)
        {
            EnsureLoaded();
            var chat = _data.chat;
            return new RiftPulsePanelConfig
            {
                initialized = true,
                position = gameplay ? chat.PlayingChatPosition : chat.MenuChatPosition,
                rotation = gameplay ? chat.PlayingChatRotation : chat.MenuChatRotation,
                rotationOffset = gameplay ? chat.PlayingChatRotationOffset : chat.MenuChatRotationOffset,
                hasSavedRotationOffset = gameplay ? chat.PlayingChatHasSavedRotationOffset : chat.MenuChatHasSavedRotationOffset,
                width = chat.ChatSize.x,
                height = chat.ChatSize.y
            };
        }

        private static void MigrateLegacyChatSchema()
        {
            var chat = _data.chat;
            if (chat.LegacyInitialized)
            {
                // Keep user-customized provider identity colors and display modes,
                // but adopt the new RiftPulse defaults for font and RGBA theme colors.
                chat.NameColorMode = Math.Max(0, Math.Min(1, chat.LegacyNameColorMode));
                chat.TwitchColor = chat.LegacyTwitchColor;
                chat.TikTokColor = chat.LegacyTikTokColor;
                chat.YouTubeColor = chat.LegacyYouTubeColor;
                chat.ReverseChatOrder = chat.LegacyReverseChatOrder;
                chat.PlatformOriginColor = chat.LegacyShowPlatformOriginColor;
            }
            if (_data.chatLobby.initialized)
            {
                chat.MenuChatPosition = _data.chatLobby.position;
                chat.MenuChatRotation = _data.chatLobby.rotation;
                chat.MenuChatRotationOffset = _data.chatLobby.rotationOffset;
                chat.MenuChatHasSavedRotationOffset = _data.chatLobby.hasSavedRotationOffset;
                chat.ChatSize = new Vector2(_data.chatLobby.width, _data.chatLobby.height);
            }
            if (_data.chatInGame.initialized)
            {
                chat.PlayingChatPosition = _data.chatInGame.position;
                chat.PlayingChatRotation = _data.chatInGame.rotation;
                chat.PlayingChatRotationOffset = _data.chatInGame.rotationOffset;
                chat.PlayingChatHasSavedRotationOffset = _data.chatInGame.hasSavedRotationOffset;
            }

            // Keep the menu and gameplay presets distinct, matching BeatSaberPlus.
            // Do not collapse the menu preset into the gameplay preset.
        }

        internal static RiftPulsePanelConfig GetBsrPlacement(bool gameplay)
        {
            EnsureLoaded();
            return gameplay ? _data.bsrInGame : _data.bsrLobby;
        }

        internal static void SaveChatSettings(float textSize, float padding, int nameColorMode,
            Color twitch, Color tiktok, Color youtube, Color background, Color highlight,
            Color text, Color ping, bool reverseChatOrder, bool showPlatformOriginColor)
        {
            EnsureLoaded();
            _data.chat.FontSize = textSize;
            _data.chat.ChatPadding = padding;
            _data.chat.NameColorMode = nameColorMode;
            _data.chat.TwitchColor = twitch;
            _data.chat.TikTokColor = tiktok;
            _data.chat.YouTubeColor = youtube;
            _data.chat.BackgroundColor = background;
            _data.chat.HighlightColor = highlight;
            _data.chat.TextColor = text;
            _data.chat.PingColor = ping;
            _data.chat.ReverseChatOrder = reverseChatOrder;
            _data.chat.PlatformOriginColor = showPlatformOriginColor;
            Save();
        }

        internal static void SaveChatState(bool gameplay, Vector3 position, Quaternion rotationOffset,
            bool hasSavedRotationOffset, Vector3 rotation, float width, float height,
            float fontSize, float padding, int nameColorMode, Color twitch, Color tiktok, Color youtube,
            Color background, Color highlight, Color text, Color ping, bool reverseChatOrder,
            bool platformOriginColor)
        {
            EnsureLoaded();
            var chat = _data.chat;
            chat.FontSize = fontSize;
            chat.ChatPadding = padding;
            chat.NameColorMode = nameColorMode;
            chat.TwitchColor = twitch;
            chat.TikTokColor = tiktok;
            chat.YouTubeColor = youtube;
            chat.BackgroundColor = background;
            chat.HighlightColor = highlight;
            chat.TextColor = text;
            chat.PingColor = ping;
            chat.ReverseChatOrder = reverseChatOrder;
            chat.PlatformOriginColor = platformOriginColor;
            if (gameplay)
            {
                chat.PlayingChatPosition = position;
                chat.PlayingChatRotation = rotation;
                chat.PlayingChatRotationOffset = rotationOffset;
                chat.PlayingChatHasSavedRotationOffset = hasSavedRotationOffset;
            }
            else
            {
                chat.MenuChatPosition = position;
                chat.MenuChatRotation = rotation;
                chat.MenuChatRotationOffset = rotationOffset;
                chat.MenuChatHasSavedRotationOffset = hasSavedRotationOffset;
            }
            chat.ChatSize = new Vector2(
                ClampFinite(width, 60f, 240f, 120f),
                ClampFinite(height, 40f, 180f, 140f));
            Save();
        }

        internal static void SaveChatPlacement(bool gameplay, Vector3 position, Quaternion rotationOffset,
            bool hasSavedRotationOffset, Vector3 rotation, float width, float height)
        {
            EnsureLoaded();
            var chat = _data.chat;
            if (gameplay)
            {
                chat.PlayingChatPosition = position;
                chat.PlayingChatRotation = rotation;
                chat.PlayingChatRotationOffset = rotationOffset;
                chat.PlayingChatHasSavedRotationOffset = hasSavedRotationOffset;
            }
            else
            {
                chat.MenuChatPosition = position;
                chat.MenuChatRotation = rotation;
                chat.MenuChatRotationOffset = rotationOffset;
                chat.MenuChatHasSavedRotationOffset = hasSavedRotationOffset;
            }
            chat.ChatSize = new Vector2(
                ClampFinite(width, 60f, 240f, 120f),
                ClampFinite(height, 40f, 180f, 140f));
            Save();
        }

        internal static void SaveBsrPlacement(bool gameplay, Vector3 position, Quaternion rotationOffset,
            Vector3 rotation, float width, float height)
        {
            EnsureLoaded();
            var target = GetBsrPlacement(gameplay);
            target.position = position;
            target.rotationOffset = rotationOffset;
            target.rotation = rotation;
            target.width = ClampFinite(width, 60f, 240f, 142f);
            target.height = ClampFinite(height, 40f, 180f, 88f);
            target.hasSavedRotationOffset = !IsDefaultPose(position, RiftPulsePcvrDefaults.BsrPanelPosition) ||
                !IsDefaultPose(rotation, RiftPulsePcvrDefaults.BsrPanelRotation) ||
                Quaternion.Angle(rotationOffset, RiftPulsePcvrDefaults.BsrPanelRotationOffset) > 0.5f;
            target.initialized = true;
            Save();
        }

        internal static RiftPulseBsrSettings GetBsrSettings()
        {
            EnsureLoaded();
            return new RiftPulseBsrSettings
            {
                command = _data.bsr.command,
                requesterCooldownSeconds = _data.bsr.requesterCooldownSeconds,
                queueLimit = _data.bsr.queueLimit
            };
        }

        internal static void SaveBsrSettings(string command, float requesterCooldownSeconds, float queueLimit)
        {
            EnsureLoaded();
            if (_data.bsr == null) _data.bsr = new RiftPulseBsrSettings();
            var commandBody = new StringBuilder();
            foreach (var character in command ?? "!BSR")
                if (char.IsLetterOrDigit(character) || character == '-' || character == '_')
                    commandBody.Append(character);
            if (commandBody.Length > 19) commandBody.Length = 19;
            _data.bsr.command = "!" + (commandBody.Length == 0 ? "BSR" : commandBody.ToString());
            _data.bsr.requesterCooldownSeconds = Math.Max(0, Math.Min(30, (int)Math.Round(requesterCooldownSeconds)));
            _data.bsr.queueLimit = Math.Max(1, Math.Min(10, (int)Math.Round(queueLimit)));
            Save();
        }

        internal static void SaveModules(bool chat, bool bsr, bool audio)
        {
            EnsureLoaded();
            _data.modules.chat = chat;
            _data.modules.bsr = bsr;
            _data.modules.audio = audio;
            _data.chat.Enabled = chat;
            _data.modules.initialized = true;
            Save();
        }

        internal static void Save()
        {
            EnsureLoadedFlag();
            try
            {
                Normalize();
                if (_data.version < 8) _data.version = 8;
                var path = ConfigPath;
                var temp = path + ".tmp";
                var serialized = JsonConvert.SerializeObject(_data, ConfigJsonSettings);
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream))
                {
                    writer.Write(serialized);
                    writer.Flush();
                    stream.Flush(true);
                }

                if (File.Exists(path))
                {
                    try { File.Replace(temp, path, null); }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(temp, path, true);
                        File.Delete(temp);
                    }
                    catch (IOException)
                    {
                        File.Copy(temp, path, true);
                        File.Delete(temp);
                    }
                }
                else
                {
                    File.Move(temp, path);
                }

                // Verify the committed file instead of silently treating a failed
                // write or truncated config as a successful settings save.
                var verified = JObject.Parse(File.ReadAllText(path));
                if (verified.Value<int?>("version") < 4 || verified["chat"] == null)
                    throw new InvalidDataException("Saved PCVR config did not pass its post-write verification.");
                if (File.Exists(temp)) File.Delete(temp);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[RiftPulse] Could not save UserData/RiftPulse/config.json: " + ex.Message);
            }
        }

        private static void EnsureLoadedFlag()
        {
            if (!_loaded) { _loaded = true; _data = new RiftPulsePcvrConfigData(); }
        }

        private static void MigrateLegacyFiles()
        {
            var chatSettings = ReadLines("pcvr-chat-panel-settings.txt");
            if (chatSettings.Length >= 17)
            {
                _data.chat.LegacyTextSize = ReadFloat(chatSettings, 11, 3.5f);
                _data.chat.LegacyPadding = ReadFloat(chatSettings, 12, 5f);
                _data.chat.LegacyNameColorMode = Mathf.Clamp(ReadInt(chatSettings, 13, 0), 0, 1);
                if (chatSettings.Length >= 26 && chatSettings[10] == "4")
                {
                    _data.chat.LegacyTwitchColor = new Color(ReadFloat(chatSettings, 17, 0.66f), ReadFloat(chatSettings, 18, 0.28f), ReadFloat(chatSettings, 19, 1f), 1f);
                    _data.chat.LegacyTikTokColor = new Color(ReadFloat(chatSettings, 20, 0.96f), ReadFloat(chatSettings, 21, 0.97f), ReadFloat(chatSettings, 22, 1f), 1f);
                    _data.chat.LegacyYouTubeColor = new Color(ReadFloat(chatSettings, 23, 1f), ReadFloat(chatSettings, 24, 0.20f), ReadFloat(chatSettings, 25, 0.20f), 1f);
                }
                _data.chat.LegacyInitialized = true;
            }

            MigrateChatPose(false, "pcvr-chat-panel-menu.pose");
            MigrateChatPose(true, "pcvr-chat-panel-game.pose");
            if (!_data.chatLobby.initialized && chatSettings.Length >= 5)
            {
                _data.chatLobby.position = new Vector3(ReadFloat(chatSettings, 0, 0f), ReadFloat(chatSettings, 1, 2.05f), ReadFloat(chatSettings, 2, 2.35f));
                _data.chatLobby.rotationOffset = new Quaternion(ReadFloat(chatSettings, 5, 0f), ReadFloat(chatSettings, 6, 0f), ReadFloat(chatSettings, 7, 0f), ReadFloat(chatSettings, 8, 1f));
                _data.chatLobby.hasSavedRotationOffset = chatSettings.Length > 9 && chatSettings[9] == "1";
                _data.chatLobby.rotation = new Vector3(ReadFloat(chatSettings, 14, 0f), ReadFloat(chatSettings, 15, 180f), ReadFloat(chatSettings, 16, 0f));
                _data.chatLobby.width = ReadFloat(chatSettings, 3, 116f);
                _data.chatLobby.height = ReadFloat(chatSettings, 4, 100f);
                _data.chatLobby.initialized = true;
            }
            if (!_data.chatInGame.initialized && _data.chatLobby.initialized)
            {
                _data.chatInGame.position = _data.chatLobby.position;
                _data.chatInGame.rotationOffset = _data.chatLobby.rotationOffset;
                _data.chatInGame.hasSavedRotationOffset = _data.chatLobby.hasSavedRotationOffset;
                _data.chatInGame.rotation = _data.chatLobby.rotation;
                _data.chatInGame.width = _data.chatLobby.width;
                _data.chatInGame.height = _data.chatLobby.height;
                _data.chatInGame.initialized = true;
            }
            MigrateBsrPose(false, "pcvr-bsr-panel-menu.pose");
            MigrateBsrPose(true, "pcvr-bsr-panel-game.pose");
            // Older PCVR releases stored one shared BSR pose. Seed both profiles
            // from that preserved pose until the player customizes them separately.
            if (!_data.bsrInGame.initialized && _data.bsrLobby.initialized)
            {
                _data.bsrInGame.position = _data.bsrLobby.position;
                _data.bsrInGame.rotationOffset = _data.bsrLobby.rotationOffset;
                _data.bsrInGame.rotation = _data.bsrLobby.rotation;
                _data.bsrInGame.width = _data.bsrLobby.width;
                _data.bsrInGame.height = _data.bsrLobby.height;
                _data.bsrInGame.initialized = true;
            }

            var modules = ReadLines("pcvr-module-preview-settings.txt");
            if (modules.Length > 0)
            {
                _data.modules.chat = modules[0] == "1";
                _data.modules.bsr = modules.Length > 1 ? modules[1] == "1" : true;
                _data.modules.audio = modules.Length > 2 ? modules[2] == "1" : true;
                _data.modules.initialized = true;
            }
            MigrateLegacyChatSchema();
        }

        private static void MigrateChatPose(bool gameplay, string fileName)
        {
            var values = ReadLines(fileName);
            if (values.Length < 3) return;
            var target = gameplay ? _data.chatInGame : _data.chatLobby;
            target.position = new Vector3(ReadFloat(values, 0, 0f), ReadFloat(values, 1, 2.05f), ReadFloat(values, 2, 2.35f));
            target.rotationOffset = values.Length >= 7
                ? new Quaternion(ReadFloat(values, 3, 0f), ReadFloat(values, 4, 0f), ReadFloat(values, 5, 0f), ReadFloat(values, 6, 1f))
                : Quaternion.identity;
            target.hasSavedRotationOffset = values.Length > 7 && values[7] == "1";
            target.rotation = new Vector3(ReadFloat(values, 8, 0f), ReadFloat(values, 9, 180f), ReadFloat(values, 10, 0f));
            target.width = ReadFloat(values, 11, 116f);
            target.height = ReadFloat(values, 12, 100f);
            var legacyDefault = (Mathf.Abs(target.position.x) < 0.0001f && Mathf.Abs(target.position.y - 1.1f) < 0.0001f && Mathf.Abs(target.position.z - 2.25f) < 0.0001f)
                || (Mathf.Abs(target.position.x) < 0.0001f && Mathf.Abs(target.position.y) < 0.0001f && Mathf.Abs(target.position.z - 2.15f) < 0.0001f)
                || (Mathf.Abs(target.position.x - 0.72f) < 0.0001f && Mathf.Abs(target.position.y + 0.12f) < 0.0001f && Mathf.Abs(target.position.z - 2.15f) < 0.0001f);
            var defaultRotation = Mathf.Abs(target.rotation.x) < 0.001f && Mathf.Abs(target.rotation.y - 180f) < 0.001f &&
                Mathf.Abs(target.rotation.z) < 0.001f && !target.hasSavedRotationOffset;
            if (legacyDefault && defaultRotation)
            {
                target.position = new Vector3(0f, 2.05f, 2.35f);
                target.rotation = new Vector3(0f, 180f, 0f);
                target.rotationOffset = Quaternion.identity;
                target.hasSavedRotationOffset = false;
            }
            target.initialized = true;
        }

        private static void MigrateBsrPose(bool gameplay, string fileName)
        {
            // BSR pose files from earlier PCVR builds are space-delimited, unlike the
            // line-delimited chat pose files. Older releases stored one shared pose
            // under pcvr-bsr-panel-pose-v3.txt; import it into the lobby profile.
            var values = ReadValues(fileName);
            if (values.Length < 7 && !gameplay)
                values = ReadValues("pcvr-bsr-panel-pose-v3.txt");
            if (values.Length < 7) return;
            var target = gameplay ? _data.bsrInGame : _data.bsrLobby;
            target.position = new Vector3(ReadFloat(values, 0, 0.25f), ReadFloat(values, 1, 3.15f), ReadFloat(values, 2, 3.5f));
            target.rotationOffset = new Quaternion(ReadFloat(values, 3, 0f), ReadFloat(values, 4, 0f), ReadFloat(values, 5, 0f), ReadFloat(values, 6, 1f));
            target.width = ReadFloat(values, 7, 142f);
            target.height = ReadFloat(values, 8, 88f);
            target.rotation = new Vector3(ReadFloat(values, 10, 0f), ReadFloat(values, 11, 180f), ReadFloat(values, 12, 0f));
            var legacyDefault = Mathf.Abs(target.position.x) < 0.0001f &&
                Mathf.Abs(target.position.y - 1.1f) < 0.0001f && Mathf.Abs(target.position.z - 2.25f) < 0.0001f;
            var defaultRotation = Mathf.Abs(target.rotation.x) < 0.001f &&
                Mathf.Abs(target.rotation.y - 180f) < 0.001f && Mathf.Abs(target.rotation.z) < 0.001f &&
                Quaternion.Angle(target.rotationOffset, Quaternion.identity) < 0.01f;
            if (legacyDefault && defaultRotation)
                target.position = new Vector3(0.25f, 3.15f, 3.5f);

            target.initialized = true;
        }

        private static string[] ReadValues(string fileName)
        {
            try
            {
                var path = RiftPulsePcvrPaths.GetPath(fileName);
                if (!File.Exists(path)) return Array.Empty<string>();
                var text = File.ReadAllText(path).Trim();
                return text.Split(new[] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            }
            catch { return Array.Empty<string>(); }
        }
        private static string[] ReadLines(string fileName)
        {
            try
            {
                var path = RiftPulsePcvrPaths.GetPath(fileName);
                return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
            }
            catch { return Array.Empty<string>(); }
        }

        private static float ReadFloat(string[] values, int index, float fallback)
        {
            return index >= 0 && index < values.Length &&
                float.TryParse(values[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value : fallback;
        }

        private static int ReadInt(string[] values, int index, int fallback)
        {
            return index >= 0 && index < values.Length && int.TryParse(values[index], out var value) ? value : fallback;
        }

        private static void CleanupMigratedFiles()
        {
            try
            {
                var names = new[] {
                    "pcvr-chat-panel-settings.txt", "pcvr-chat-panel-menu.pose", "pcvr-chat-panel-game.pose",
                    "pcvr-bsr-panel-menu.pose", "pcvr-bsr-panel-game.pose", "pcvr-bsr-panel-pose-v3.txt",
                    "pcvr-module-preview-settings.txt"
                };
                foreach (var name in names)
                {
                    var path = RiftPulsePcvrPaths.GetPath(name);
                    if (File.Exists(path)) File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[RiftPulse] Legacy config cleanup was deferred: " + ex.Message);
            }
        }

        internal static void CleanupLegacyChatWorldPose()
        {
            try
            {
                var path = RiftPulsePcvrPaths.GetPath("pcvr-chat-panel-position.dat");
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
    }
}