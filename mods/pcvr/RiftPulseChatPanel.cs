using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RiftPulse.Pcvr
{
    /// <summary>
    /// Stores PCVR identity and panel preferences beside the Beat Saber install,
    /// so reinstalling or updating the mod does not reset the user's setup.
    /// Legacy LocalAppData files are copied once and left untouched.
    /// </summary>
    internal static class RiftPulseChatPanelPreferences
    {
        private static bool _loaded;
        private static bool _profileInitialized;
        private static bool _activeGameplayProfile;
        private static bool? _settingsProfileOverride;
        private static float _x = 0f;
        private static float _y = 4.1f;
        private static float _z = 3.5f;
        private static float _width = 120f;
        private static float _height = 140f;
        private static float _textSize = 3.4f;
        private static float _padding = 5f;
        private static int _nameColorMode;
        private static Color _twitchColor = new Color(0.66f, 0.28f, 1f, 1f);
        private static Color _tiktokColor = new Color(0.96f, 0.97f, 1f, 1f);
        private static Color _youtubeColor = new Color(1f, 0.20f, 0.20f, 1f);
        private static Color _backgroundColor = new Color(0f, 0f, 0f, 0.9f);
        private static Color _highlightColor = new Color(0.57f, 0.28f, 1f, 0.12f);
        private static Color _textColor = Color.white;
        private static Color _pingColor = new Color(0.9f, 0f, 0f, 0.36f);
        private static bool _reverseChatOrder;
        private static bool _showPlatformOriginColor = true;
        private static float _rotationX = 325f;
        private static float _rotationY;
        private static float _rotationZ;
        private static bool _rotationChanged;
        private static bool _settingsPoseCaptured;
        private static Vector3 _settingsCameraPosition;
        private static Vector3 _settingsCameraRight;
        private static Vector3 _settingsCameraUp;
        private static Vector3 _settingsCameraForward;
        private static Quaternion _settingsCameraRotation = Quaternion.identity;
        private static Quaternion _savedRotationOffset = Quaternion.identity;
        private static bool _hasSavedRotationOffset;

        // Named defaults are kept separate from the editable/saved user pose.
        // Chat lobby matches the BeatSaber+ Chat placement preset.
        private static readonly Vector3 MenuDefaultPosition = new Vector3(0f, 4.1f, 3.5f);
        private static readonly Vector3 GameplayDefaultPosition = new Vector3(0f, 4.2f, 5.8f);
        private static readonly Vector3 DefaultRotation = new Vector3(325f, 0f, 0f);

        private static string SettingsPath
        {
            get
            {
                return RiftPulsePcvrPaths.GetPath("pcvr-chat-panel-settings.txt");
            }
        }

        internal static float X { get { Load(); return _x; } }
        internal static float Y { get { Load(); return _y; } }
        internal static float Z { get { Load(); return _z; } }
        internal static float Width { get { Load(); return _width; } }
        internal static float Height { get { Load(); return _height; } }
        internal static float TextSize { get { Load(); return _textSize; } }
        internal static float Padding { get { Load(); return _padding; } }
        internal static float RotationX { get { Load(); return _rotationX; } }
        internal static float RotationY { get { Load(); return _rotationY; } }
        internal static float RotationZ { get { Load(); return _rotationZ; } }
        internal static int NameColorMode { get { Load(); return _nameColorMode; } }
        internal static Color TwitchColor { get { Load(); return _twitchColor; } }
        internal static Color TikTokColor { get { Load(); return _tiktokColor; } }
        internal static Color YouTubeColor { get { Load(); return _youtubeColor; } }
        internal static Color BackgroundColor { get { Load(); return _backgroundColor; } }
        internal static Color HighlightColor { get { Load(); return _highlightColor; } }
        internal static Color TextColor { get { Load(); return _textColor; } }
        internal static Color PingColor { get { Load(); return _pingColor; } }
        internal static bool ReverseChatOrder { get { Load(); return _reverseChatOrder; } }
        internal static bool ShowPlatformOriginColor { get { Load(); return _showPlatformOriginColor; } }
        internal static Color GetProviderColor(string provider) =>
            provider.Equals("twitch", StringComparison.OrdinalIgnoreCase) ? TwitchColor :
            provider.Equals("youtube", StringComparison.OrdinalIgnoreCase) ? YouTubeColor :
            provider.Equals("tiktok", StringComparison.OrdinalIgnoreCase) ? TikTokColor : Color.white;
        internal static bool CurrentIsGameplayScene => IsGameplayScene();
        internal static string NameColorModeLabel => NameColorMode == 0 ? "PLATFORM COLORS" : "CHATTER COLORS";
        private static RiftPulseChatConfig Config => RiftPulsePcvrConfigStore.Data.chat;
        internal static bool Enabled { get { Load(); return Config.Enabled; } }
        internal static bool AlignWithFloor { get { Load(); return Config.AlignWithFloor; } }
        internal static bool ShowLockIcon { get { Load(); return Config.ShowLockIcon; } }
        internal static bool FollowEnvironementRotation { get { Load(); return Config.FollowEnvironementRotation; } }
        internal static bool ShowViewerCount { get { Load(); return Config.ShowViewerCount; } }
        internal static bool ShowFollowEvents { get { Load(); return Config.ShowFollowEvents; } }
        internal static bool ShowSubscriptionEvents { get { Load(); return Config.ShowSubscriptionEvents; } }
        internal static bool ShowBitsCheeringEvents { get { Load(); return Config.ShowBitsCheeringEvents; } }
        internal static bool ShowChannelPointsEvent { get { Load(); return Config.ShowChannelPointsEvent; } }
        internal static bool FilterViewersCommands { get { Load(); return Config.FilterViewersCommands; } }
        internal static bool FilterBroadcasterCommands { get { Load(); return Config.FilterBroadcasterCommands; } }
        internal static IReadOnlyList<string> ModerationKeys { get { Load(); return Config.ModerationKeys; } }

        internal static void SetFeature(string feature, bool value)
        {
            Load();
            switch (feature)
            {
                case "Enabled": Config.Enabled = value; break;
                case "AlignWithFloor": Config.AlignWithFloor = value; break;
                case "ShowLockIcon": Config.ShowLockIcon = value; break;
                case "FollowEnvironementRotation": Config.FollowEnvironementRotation = value; break;
                case "ShowViewerCount": Config.ShowViewerCount = value; break;
                case "ShowFollowEvents": Config.ShowFollowEvents = value; break;
                case "ShowSubscriptionEvents": Config.ShowSubscriptionEvents = value; break;
                case "ShowBitsCheeringEvents": Config.ShowBitsCheeringEvents = value; break;
                case "ShowChannelPointsEvent": Config.ShowChannelPointsEvent = value; break;
                case "FilterViewersCommands": Config.FilterViewersCommands = value; break;
                case "FilterBroadcasterCommands": Config.FilterBroadcasterCommands = value; break;
                default: return;
            }
            RiftPulsePcvrConfigStore.Save();
            if (feature == "AlignWithFloor" || feature == "FollowEnvironementRotation")
                _rotationChanged = true;
            if (feature == "Enabled") ApplyEnabledState();
            else RiftPulseChatPanel.ApplyPreferences();
            if (RiftPulseChatPanel.Instance != null) RiftPulseChatPanel.Instance.ReapplyLastFeed();
        }

        internal static bool GetFeature(string feature)
        {
            Load();
            switch (feature)
            {
                case "Enabled": return Config.Enabled;
                case "AlignWithFloor": return Config.AlignWithFloor;
                case "ShowLockIcon": return Config.ShowLockIcon;
                case "FollowEnvironementRotation": return Config.FollowEnvironementRotation;
                case "ShowViewerCount": return Config.ShowViewerCount;
                case "ShowFollowEvents": return Config.ShowFollowEvents;
                case "ShowSubscriptionEvents": return Config.ShowSubscriptionEvents;
                case "ShowBitsCheeringEvents": return Config.ShowBitsCheeringEvents;
                case "ShowChannelPointsEvent": return Config.ShowChannelPointsEvent;
                case "FilterViewersCommands": return Config.FilterViewersCommands;
                case "FilterBroadcasterCommands": return Config.FilterBroadcasterCommands;
                default: return false;
            }
        }

        internal static void ApplyEnabledState()
        {
            if (RiftPulseChatPanel.Instance != null)
                RiftPulseChatPanel.Instance.SetChatEnabled(Enabled);
        }

        private static bool IsGameplayScene()
        {
            try
            {
                var name = SceneManager.GetActiveScene().name ?? string.Empty;
                return name.IndexOf("GameCore", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Gameplay", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        private static string ProfilePath(bool gameplay)
        {
            return RiftPulsePcvrPaths.GetPath(gameplay ? "pcvr-chat-panel-game.pose" : "pcvr-chat-panel-menu.pose");
        }

        internal static void SavePlacementProfile()
        {
            RiftPulsePcvrConfigStore.SaveChatPlacement(_activeGameplayProfile,
                new Vector3(_x, _y, _z), _savedRotationOffset, _hasSavedRotationOffset,
                new Vector3(_rotationX, _rotationY, _rotationZ), _width, _height);
        }

        private static void LoadPlacementProfile()
        {
            var saved = RiftPulsePcvrConfigStore.GetChatPlacement(_activeGameplayProfile);
            if (saved.initialized)
            {
                _x = Mathf.Clamp(saved.position.x, -5f, 5f);
                _y = Mathf.Clamp(saved.position.y, -10f, 10f);
                _z = Mathf.Clamp(saved.position.z, 0.3f, 8f);
                _savedRotationOffset = saved.rotationOffset;
                _hasSavedRotationOffset = saved.hasSavedRotationOffset;
                _rotationX = Mathf.Clamp(saved.rotation.x, -360f, 360f);
                _rotationY = Mathf.Clamp(saved.rotation.y, 0f, 360f);
                _rotationZ = Mathf.Clamp(saved.rotation.z, -180f, 180f);
                _width = Mathf.Clamp(saved.width, 60f, 240f);
                _height = Mathf.Clamp(saved.height, 40f, 180f);
                return;
            }
            var chat = RiftPulsePcvrConfigStore.Data.chat;
            var position = _activeGameplayProfile ? chat.PlayingChatPosition : chat.MenuChatPosition;
            var rotation = _activeGameplayProfile ? chat.PlayingChatRotation : chat.MenuChatRotation;
            _x = position.x; _y = position.y; _z = position.z;
            _width = chat.ChatSize.x; _height = chat.ChatSize.y;
            _rotationX = rotation.x; _rotationY = rotation.y; _rotationZ = rotation.z;
            _savedRotationOffset = Quaternion.identity;
            _hasSavedRotationOffset = false;
            SavePlacementProfile();
        }
        private static bool SwitchPlacementProfile(bool gameplay)
        {
            if (!_profileInitialized)
            {
                _activeGameplayProfile = gameplay;
                _profileInitialized = true;
                LoadPlacementProfile();
                return true;
            }
            if (gameplay == _activeGameplayProfile) return false;
            // Flush a just-finished controller drag before changing profiles;
            // otherwise a shutdown/profile switch inside the 250 ms throttle
            // window could restore the previous pose on the next launch.
            var activePanel = RiftPulseChatPanel.Instance;
            if (activePanel != null) activePanel.PersistCurrentPlacement(force: true);
            SavePlacementProfile();
            _activeGameplayProfile = gameplay;
            LoadPlacementProfile();
            _rotationChanged = true;
            return true;
        }

        internal static bool RefreshPlacementProfile()
        {
            var gameplay = _settingsProfileOverride ?? IsGameplayScene();
            return SwitchPlacementProfile(gameplay);
        }

        internal static bool EditingGameplayProfile => _activeGameplayProfile;

        internal static void SelectSettingsProfile(bool gameplay)
        {
            _settingsProfileOverride = gameplay;
            if (SwitchPlacementProfile(gameplay))
                RiftPulseChatPanel.ApplyPreferences();
        }

        // Spatial placement uses a level horizon. Using the raw HMD forward/up
        // vectors tilts the distance offset downward when the player looks down,
        // which can put a "2.15 m in front" panel on the floor.
        internal static Vector3 AnchorPosition(Transform cameraTransform)
        {
            if (cameraTransform == null) return Vector3.zero;

            // Prefer the stable XR tracking-origin root. Some PCVR runtimes
            // report the root below the actual floor after recentering, though,
            // so validate its vertical offset against the tracked HMD position.
            var root = cameraTransform.root;
            var anchor = root != null ? root.position : cameraTransform.position;
            var trackedHeadHeight = cameraTransform.position.y - anchor.y;
            if (trackedHeadHeight < 0.75f || trackedHeadHeight > 2.35f)
            {
                var localHeadHeight = cameraTransform.localPosition.y;
                if (localHeadHeight < 0.75f || localHeadHeight > 2.35f)
                    localHeadHeight = 1.6f;
                anchor.y = cameraTransform.position.y - localHeadHeight;
            }
            return anchor;
        }

        internal static Vector3 HorizontalForward(Transform cameraTransform)
        {
            // Placement is anchored to the XR tracking-origin frame, not the HMD's
            // live gaze/yaw. Looking around at startup must not rotate or relocate
            // the default panels. The tracked head is only a fallback for runtimes
            // that do not expose a usable origin transform.
            var origin = cameraTransform != null && cameraTransform.root != null
                ? cameraTransform.root
                : cameraTransform;
            var forward = origin != null ? origin.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f && cameraTransform != null)
            {
                forward = cameraTransform.forward;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            return forward.normalized;
        }

        internal static Vector3 HorizontalRight(Transform cameraTransform)
        {
            return Vector3.Cross(Vector3.up, HorizontalForward(cameraTransform)).normalized;
        }

        internal static Quaternion HorizontalCameraRotation(Transform cameraTransform)
        {
            return Quaternion.LookRotation(HorizontalForward(cameraTransform), Vector3.up);
        }

        internal static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            RiftPulsePcvrConfigStore.EnsureLoaded();
            if (!_profileInitialized)
            {
                _activeGameplayProfile = IsGameplayScene();
                _profileInitialized = true;
            }
            var saved = RiftPulsePcvrConfigStore.Data.chat;
            _textSize = Mathf.Clamp(saved.FontSize, 1.5f, 7f);
            _padding = Mathf.Clamp(saved.ChatPadding, 0f, 18f);
            _nameColorMode = Mathf.Clamp(saved.NameColorMode, 0, 1);
            _twitchColor = saved.TwitchColor;
            _tiktokColor = saved.TikTokColor;
            _youtubeColor = saved.YouTubeColor;
            _backgroundColor = saved.BackgroundColor;
            _highlightColor = saved.HighlightColor;
            _textColor = saved.TextColor;
            _pingColor = saved.PingColor;
            _reverseChatOrder = saved.ReverseChatOrder;
            _showPlatformOriginColor = saved.PlatformOriginColor;
            LoadPlacementProfile();
        }
        internal static void SetX(float value) { Load(); _x = Mathf.Clamp(value, -5f, 5f); SaveAndApply(); }
        internal static void SetY(float value) { Load(); _y = Mathf.Clamp(value, -10f, 10f); SaveAndApply(); }
        internal static void SetZ(float value) { Load(); _z = Mathf.Clamp(value, 0.3f, 8f); SaveAndApply(); }
        internal static void SetWidth(float value) { Load(); _width = Mathf.Clamp(value, 60f, 240f); SaveAndApply(); }
        internal static void SetHeight(float value) { Load(); _height = Mathf.Clamp(value, 40f, 180f); SaveAndApply(); }
        internal static void SetTextSize(float value) { Load(); _textSize = Mathf.Clamp(value, 1.5f, 7f); SaveAndApply(); }
        internal static void SetPadding(float value) { Load(); _padding = Mathf.Clamp(value, 0f, 18f); SaveAndApply(); }
        internal static void SetTwitchR(float value) { Load(); _twitchColor.r = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetTwitchG(float value) { Load(); _twitchColor.g = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetTwitchB(float value) { Load(); _twitchColor.b = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetTikTokR(float value) { Load(); _tiktokColor.r = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetTikTokG(float value) { Load(); _tiktokColor.g = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetTikTokB(float value) { Load(); _tiktokColor.b = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetYouTubeR(float value) { Load(); _youtubeColor.r = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetYouTubeG(float value) { Load(); _youtubeColor.g = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetYouTubeB(float value) { Load(); _youtubeColor.b = Mathf.Clamp01(value); SaveAndApply(); }
        internal static void SetProviderColor(string provider, Color color)
        {
            Load();
            color.a = 1f;
            if (string.Equals(provider, "twitch", StringComparison.OrdinalIgnoreCase)) _twitchColor = color;
            else if (string.Equals(provider, "tiktok", StringComparison.OrdinalIgnoreCase)) _tiktokColor = color;
            else if (string.Equals(provider, "youtube", StringComparison.OrdinalIgnoreCase)) _youtubeColor = color;
            else return;
            SaveAndApply();
            if (RiftPulseChatPanel.Instance != null) RiftPulseChatPanel.Instance.ReapplyLastFeed();
        }
        internal static void SetRotationX(float value) { Load(); _rotationX = Mathf.Clamp(value, -360f, 360f); _rotationChanged = true; SaveAndApply(); }
        internal static void SetRotationY(float value) { Load(); _rotationY = Mathf.Clamp(value, 0f, 360f); _rotationChanged = true; SaveAndApply(); }
        internal static void SetRotationZ(float value) { Load(); _rotationZ = Mathf.Clamp(value, -180f, 180f); _rotationChanged = true; SaveAndApply(); }
        internal static void ToggleNameColorMode() { Load(); _nameColorMode = _nameColorMode == 0 ? 1 : 0; SaveFile(); if (RiftPulseChatPanel.Instance != null) RiftPulseChatPanel.Instance.ReapplyLastFeed(); }

        internal static bool ConsumeRotationChanged() { var changed = _rotationChanged; _rotationChanged = false; return changed; }

        private static Quaternion ConfiguredRotation =>
            Quaternion.Euler(_rotationX, _rotationY, _rotationZ);

        internal static Quaternion GetEnvironmentRotation(Transform cameraTransform)
        {
            Load();
            if (!FollowEnvironementRotation) return Quaternion.identity;
            return AlignWithFloor ? HorizontalCameraRotation(cameraTransform) : cameraTransform.rotation;
        }

        internal static Quaternion GetInitialPanelRotation(Transform cameraTransform, Vector3 panelPosition)
        {
            Load();
            var baseRotation = GetEnvironmentRotation(cameraTransform) * ConfiguredRotation;
            return _hasSavedRotationOffset ? baseRotation * _savedRotationOffset : baseRotation;
        }

        internal static void SaveRotationOffset(Quaternion worldRotation, Quaternion referenceCameraRotation)
        {
            Load();
            var baseRotation = referenceCameraRotation * ConfiguredRotation;
            _savedRotationOffset = Quaternion.Inverse(baseRotation) * worldRotation;
            _hasSavedRotationOffset = true;
        }

        internal static void ResetForRecenter()
        {
            Load();
            // Recenter is the explicit "Default preset" action. Do not read the
            // editable pose back from config here: those fields now also hold the
            // user's custom placement, so doing that would make Recenter a no-op.
            var position = _activeGameplayProfile ? GameplayDefaultPosition : MenuDefaultPosition;
            _x = position.x;
            _y = position.y;
            _z = position.z;
            _rotationX = DefaultRotation.x;
            _rotationY = DefaultRotation.y;
            _rotationZ = DefaultRotation.z;
            _width = 120f;
            _height = 140f;
            _savedRotationOffset = Quaternion.identity;
            _hasSavedRotationOffset = false;
            _rotationChanged = true;
            SaveAndApply();
        }

        internal static Quaternion SettingsCameraRotation(Transform cameraTransform)
        {
            return _settingsPoseCaptured ? _settingsCameraRotation : HorizontalCameraRotation(cameraTransform);
        }

        internal static Quaternion CapturedSettingsCameraRotation { get { return _settingsCameraRotation; } }

        internal static void BeginSettingsEdit()
        {
            RefreshPlacementProfile();
            _settingsProfileOverride = _activeGameplayProfile;
            var camera = Camera.main;
            if (camera == null) return;
            var transform = camera.transform;
            _settingsCameraPosition = AnchorPosition(transform);
            _settingsCameraRight = HorizontalRight(transform);
            _settingsCameraUp = Vector3.up;
            _settingsCameraForward = HorizontalForward(transform);
            _settingsCameraRotation = HorizontalCameraRotation(transform);
            _settingsPoseCaptured = true;
        }

        internal static void EndSettingsEdit()
        {
            _settingsPoseCaptured = false;
            _settingsProfileOverride = null;
            if (SwitchPlacementProfile(IsGameplayScene()))
                RiftPulseChatPanel.ApplyPreferences();
        }

        internal static bool TryGetSettingsPose(out Vector3 position, out Vector3 right, out Vector3 up, out Vector3 forward)
        {
            position = _settingsCameraPosition;
            right = _settingsCameraRight;
            up = _settingsCameraUp;
            forward = _settingsCameraForward;
            return _settingsPoseCaptured;
        }

        internal static void SyncPositionFromWorld(Vector3 position, Transform cameraTransform)
        {
            Load();
            var delta = position - AnchorPosition(cameraTransform);
            // X/Z are relative to the stable XR tracking origin, not the moving HMD.
            _x = Mathf.Clamp(Vector3.Dot(delta, HorizontalRight(cameraTransform)), -5f, 5f);
            _y = Mathf.Clamp(delta.y, -10f, 10f);
            _z = Mathf.Clamp(Vector3.Dot(delta, HorizontalForward(cameraTransform)), 0.3f, 8f);
        }

        internal static void SetDisplayColor(string target, Color color)
        {
            Load();
            // The hue wheel changes RGB while preserving each schema-defined alpha.
            switch (target)
            {
                case "background": color.a = _backgroundColor.a; _backgroundColor = color; break;
                case "highlight": color.a = _highlightColor.a; _highlightColor = color; break;
                case "text": color.a = _textColor.a; _textColor = color; break;
                case "ping": color.a = _pingColor.a; _pingColor = color; break;
                default: return;
            }
            SaveFile();
            RiftPulseChatPanel.ApplyPreferences();
            if (RiftPulseChatPanel.Instance != null) RiftPulseChatPanel.Instance.ReapplyLastFeed();
        }

        internal static void ToggleReverseChatOrder()
        {
            Load(); _reverseChatOrder = !_reverseChatOrder; SaveFile();
            if (RiftPulseChatPanel.Instance != null) RiftPulseChatPanel.Instance.ReapplyLastFeed();
        }

        internal static void TogglePlatformOriginColor()
        {
            Load(); _showPlatformOriginColor = !_showPlatformOriginColor; SaveFile();
            if (RiftPulseChatPanel.Instance != null) RiftPulseChatPanel.Instance.ReapplyLastFeed();
        }

        private static void SaveFile()
        {
            RiftPulsePcvrConfigStore.SaveChatSettings(_textSize, _padding, _nameColorMode,
                _twitchColor, _tiktokColor, _youtubeColor, _backgroundColor, _highlightColor,
                _textColor, _pingColor, _reverseChatOrder, _showPlatformOriginColor);
        }
        private static void SaveAndApply()
        {
            RiftPulsePcvrConfigStore.SaveChatState(_activeGameplayProfile,
                new Vector3(_x, _y, _z), _savedRotationOffset, _hasSavedRotationOffset,
                new Vector3(_rotationX, _rotationY, _rotationZ), _width, _height,
                _textSize, _padding, _nameColorMode, _twitchColor, _tiktokColor, _youtubeColor,
                _backgroundColor, _highlightColor, _textColor, _pingColor,
                _reverseChatOrder, _showPlatformOriginColor);
            RiftPulseChatPanel.ApplyPreferences();
        }
    }

    /// <summary>
    /// A genuine world-space BSML screen. The built-in grab handle lets VR
    /// controllers move it around the play space; it is never parented to Camera.
    /// </summary>
    internal sealed class RiftPulseChatPanel : MonoBehaviour
    {
        private static RiftPulseChatPanel? _instance;
        internal static RiftPulseChatPanel? Instance => _instance;

        private FloatingScreen? _panel;
        private Image? _headerBackground;
        private TextMeshProUGUI? _headerText;
        private TextMeshProUGUI? _text;
        private TextMeshProUGUI? _handleLabel;
        private Image[]? _platformMarkParts;
        private readonly List<Image> _messageLogoImages = new List<Image>();
        private static TMP_FontAsset? _cachedPanelFont;
        private static bool _panelFontLookupCompleted;
        private static readonly string[] PreferredFontFamilies = { "roboto", "noto sans", "arial", "liberation" };
        private static readonly Dictionary<string, Sprite> ProviderLogoSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private bool _moveRequested;
        private bool _panelOpenRequested;
        private bool _hasPersistedPanelPose;
        private Vector3 _lastPersistedPanelPosition;
        private Quaternion _lastPersistedPanelRotation = Quaternion.identity;
        private float _nextPosePersistAt;
        private bool _chatEnabled = true;
        private readonly ConcurrentQueue<Action> _pendingUiActions = new ConcurrentQueue<Action>();
        // Keep the newest response for panel recreation separate from the last
        // response actually rendered. AcceptFeed caches before Update drains the
        // UI queue, so comparing against _lastFeedJson would suppress every poll.
        private string _lastFeedJson = string.Empty;
        private string _lastRenderedFeedJson = string.Empty;
        private float _nextPanelCreateAttemptAt;
        private bool _loggedBsmlNotReady;

        internal void ReapplyLastFeed()
        {
            if (!string.IsNullOrEmpty(_lastFeedJson))
                _pendingUiActions.Enqueue(() => RenderFeed(_lastFeedJson, force: true));
        }

        internal void SetChatEnabled(bool enabled)
        {
            _chatEnabled = enabled;
            if (!enabled) _panelOpenRequested = false;
            if (_panel != null) _panel.gameObject.SetActive(enabled && _panelOpenRequested);
        }

        private static string PlacementPath
        {
            get
            {
                return RiftPulsePcvrPaths.GetPath("pcvr-chat-panel-position.dat");
            }
        }

        public static void Initialize()
        {
            RiftPulseChatPanelPreferences.Load();
            if (_instance != null) return;
            var host = new GameObject("RiftPulse World Chat Driver");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<RiftPulseChatPanel>();
            _instance._chatEnabled = RiftPulseChatPanelPreferences.Enabled;
            if (!_instance._chatEnabled && _instance._panel != null)
                _instance._panel.gameObject.SetActive(false);
        }

        public static void Shutdown()
        {
            if (_instance == null) return;
            _instance.DestroyPanel(savePlacement: true);
            Destroy(_instance.gameObject);
            _instance = null;
        }

        public static void Show()
        {
            Initialize();
            if (_instance == null || !_instance._chatEnabled) return;
            _instance._panelOpenRequested = true;
            if (_instance._panel != null)
            {
                _instance._panel.gameObject.SetActive(true);
                _instance.ReapplyLastFeed();
            }
        }

        public static void RequestReposition()
        {
            RiftPulseChatPanelPreferences.ResetForRecenter();
            Initialize();
            if (_instance == null || !_instance._chatEnabled) return;
            _instance._panelOpenRequested = true;
            _instance._moveRequested = true;
        }

        private void SetFeedStatus(string detail)
        {
            if (_panel != null) _panel.gameObject.SetActive(_chatEnabled && _panelOpenRequested);
            if (_headerText != null) _headerText.text = "RiftPulse";
            if (_text == null) return;
            _text.gameObject.SetActive(true);
            _text.enabled = true;
            _text.text = detail;
        }

        internal static void AcceptFeedStatus(string status)
        {
            var instance = _instance;
            if (instance != null) instance._pendingUiActions.Enqueue(() => instance.SetFeedStatus(status));
        }

        internal static void AcceptFeed(string json)
        {
            var instance = _instance;
            if (instance == null) return;
            instance._lastFeedJson = json ?? string.Empty;
            if (!instance._panelOpenRequested || instance._panel == null) return;
            instance._pendingUiActions.Enqueue(() => instance.RenderFeed(json));
        }

        internal static void ApplyPreferences()
        {
            var instance = _instance;
            if (instance == null || instance._panel == null)
            {
                // A stale manually dragged position must not override new X/Y/Z values.
                try { File.Delete(PlacementPath); } catch { }
                return;
            }
            instance._pendingUiActions.Enqueue(instance.ApplyPreferencesOnMainThread);
        }

        private void ApplyPreferencesOnMainThread()
        {
            if (_panel == null) return;
            var camera = Camera.main;
            Vector3 cameraPosition, right, up, forward;
            var captured = RiftPulseChatPanelPreferences.TryGetSettingsPose(out cameraPosition, out right, out up, out forward);
            if (captured || camera != null)
            {
                if (!captured)
                {
                    var cameraTransform = camera!.transform;
                    cameraPosition = RiftPulseChatPanelPreferences.AnchorPosition(cameraTransform);
                    right = RiftPulseChatPanelPreferences.HorizontalRight(cameraTransform);
                    up = Vector3.up;
                    forward = RiftPulseChatPanelPreferences.HorizontalForward(cameraTransform);
                }
                var position = cameraPosition + right * RiftPulseChatPanelPreferences.X
                    + up * RiftPulseChatPanelPreferences.Y + forward * RiftPulseChatPanelPreferences.Z;
                _panel.ScreenPosition = position;
                var activeCameraTransform = camera != null ? camera.transform : null;
                if (activeCameraTransform != null && RiftPulseChatPanelPreferences.ConsumeRotationChanged())
                    _panel.ScreenRotation = RiftPulseChatPanelPreferences.GetInitialPanelRotation(activeCameraTransform, position);
            }
            _panel.ScreenSize = new Vector2(RiftPulseChatPanelPreferences.Width, RiftPulseChatPanelPreferences.Height);
            // Keep the see-through surface after live width/height changes as well as initial creation.
            ApplyTexturePanelBackgrounds(_panel);
            if (_text != null) { _text.fontSize = RiftPulseChatPanelPreferences.TextSize; _text.fontStyle = FontStyles.Normal; _text.color = RiftPulseChatPanelPreferences.TextColor; }
            if (_headerBackground != null) RiftPulseTextureFactory.ApplySolidColor(_headerBackground, RiftPulseChatPanelPreferences.HighlightColor, false);
            if (_headerBackground != null)
            {
                var backgroundRect = _headerBackground.GetComponent<RectTransform>();
                backgroundRect.anchoredPosition = new Vector2(0f, RiftPulseChatPanelPreferences.Height * 0.5f - 3.5f);
                backgroundRect.sizeDelta = new Vector2(RiftPulseChatPanelPreferences.Width, 7f);
            }
            if (_headerText != null)
            {
                var headerRect = _headerText.GetComponent<RectTransform>();
                var headerY = RiftPulseChatPanelPreferences.Height * 0.5f - 3.5f;
                headerRect.anchoredPosition = new Vector2(0f, headerY);
                headerRect.sizeDelta = new Vector2(Mathf.Max(24f, RiftPulseChatPanelPreferences.Width - 8f), 5.8f);
                _headerText.fontSize = 3.2f;
                _headerText.fontStyle = FontStyles.Bold;
                _headerText.text = "RiftPulse";
            }
            if (_text != null)
            {
                var textRect = _text.GetComponent<RectTransform>();
                var padding = RiftPulseChatPanelPreferences.Padding;
                textRect.anchoredPosition = new Vector2(padding + 2f, -6f);
                textRect.sizeDelta = new Vector2(
                    Mathf.Max(24f, RiftPulseChatPanelPreferences.Width - padding * 2f - 4f),
                    Mathf.Max(18f, RiftPulseChatPanelPreferences.Height - 16f - padding * 2f));
            }
            if (_handleLabel != null)
            {
                var handleRect = _handleLabel.GetComponent<RectTransform>();
                handleRect.anchoredPosition = new Vector2(0f, -RiftPulseChatPanelPreferences.Height * 0.5f + 2.2f);
                handleRect.sizeDelta = new Vector2(
                    Mathf.Min(42f, RiftPulseChatPanelPreferences.Width * 0.45f), 3.5f);
            }
            UpdatePlatformMarkPosition();
            ApplyGrabHandleStyle();
            // Slider-applied transforms are already persisted by the five preference setters.
            // Reset the drag baseline so the settings edit is not mistaken for controller movement.
            MarkCurrentPanelPosePersisted();
        }

        private void Update()
        {
            if (RiftPulseChatPanelPreferences.RefreshPlacementProfile())
            {
                // The chat FloatingScreen is detached and DontDestroyOnLoad. Keep
                // its Unity hierarchy alive across lobby/gameplay transitions and
                // only move/resize it for the newly selected saved profile.
                ApplyPreferencesOnMainThread();
            }
            // HttpClient can finish on a worker thread. Apply all Unity and
            // TextMeshPro changes from this Update loop on the Unity main thread.
            while (_pendingUiActions.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[RiftPulse] Could not update the PCVR chat panel: " + exception.Message);
                }
            }

            if (_moveRequested)
            {
                DestroyPanel(savePlacement: false);
                try { File.Delete(PlacementPath); } catch { }
                _moveRequested = false;
            }

            // Keep the device feed alive for the independent TTS / Sound Alerts
            // module even when the Chat display itself is disabled.

            if (!_chatEnabled || !RiftPulseModuleRegistry.IsInstalled("chat"))
            {
                if (_panel != null && _panel.gameObject.activeSelf)
                    _panel.gameObject.SetActive(false);
                return;
            }

            // Enabled controls the feed/service, not the visible world-space
            // surface. Only an explicit Open Chat Panel / Recenter action
            // allocates and displays this FloatingScreen.
            if (!_panelOpenRequested)
            {
                if (_panel != null && _panel.gameObject.activeSelf)
                    _panel.gameObject.SetActive(false);
                return;
            }
            if (_panel == null)
            {
                var now = Time.realtimeSinceStartup;
                if (now < _nextPanelCreateAttemptAt) return;
                _nextPanelCreateAttemptAt = now + 1.0f;

                if (!RiftPulseBsmlReadiness.IsReady)
                {
                    if (!_loggedBsmlNotReady)
                    {
                        Debug.Log("[RiftPulse] Chat panel is waiting for Beat Saber/BSML dependency injection to finish.");
                        _loggedBsmlNotReady = true;
                    }
                    return;
                }

                _loggedBsmlNotReady = false;
                try
                {
                    if (!CreatePanel()) return;
                }
                catch (Exception exception)
                {
                    _nextPanelCreateAttemptAt = Time.realtimeSinceStartup + 2.0f;
                    Debug.LogWarning("[RiftPulse] Chat panel creation was deferred and will retry: " + exception.Message);
                    return;
                }

                if (!string.IsNullOrEmpty(_lastFeedJson))
                    RenderFeed(_lastFeedJson, force: true);
            }
            if (_panel != null && !_panel.gameObject.activeSelf)
                _panel.gameObject.SetActive(true);

            // Only a world-space panel transform change indicates a controller drag.
            // Head movement alone does not alter ScreenPosition, so it cannot overwrite X/Y/Z.
            SavePlacement();

        }

        internal static TMP_FontAsset? ResolvePanelFont()
        {
            // Font discovery scans every loaded TMP asset. Cache the result so a
            // lobby/game transition never repeats a full Resources search while
            // rebuilding chat text elements.
            if (_cachedPanelFont != null) return _cachedPanelFont;
            var fonts = _panelFontLookupCompleted ? Array.Empty<TMP_FontAsset>() : Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            _panelFontLookupCompleted = true;
            for (var family = 0; family < PreferredFontFamilies.Length; family++)
            {
                for (var i = 0; i < fonts.Length; i++)
                {
                    if (fonts[i] == null) continue;
                    if (fonts[i].name.IndexOf(PreferredFontFamilies[family], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _cachedPanelFont = fonts[i];
                        return _cachedPanelFont;
                    }
                }
            }
            _cachedPanelFont = TMP_Settings.defaultFontAsset;
            if (_cachedPanelFont != null) return _cachedPanelFont;
            for (var i = 0; i < fonts.Length; i++)
                if (fonts[i] != null) return _cachedPanelFont = fonts[i];
            return null;
        }

        private TextMeshProUGUI CreatePanelText(
            RectTransform parent, string objectName, Vector2 position, Vector2 size,
            float fontSize, TextAlignmentOptions alignment)
        {
            var textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            var text = textObject.GetComponent<TextMeshProUGUI>();
            var font = ResolvePanelFont();
            if (font != null) text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = FontStyles.Normal;
            text.enableWordWrapping = true;
            text.alignment = alignment;
            text.color = new Color(0.91f, 0.93f, 1f, 1f);
            text.richText = true;
            text.raycastTarget = false;
            textObject.SetActive(true);
            return text;
        }

        private static Sprite? LoadProviderLogo(string provider)
        {
            if (ProviderLogoSprites.TryGetValue(provider, out var cached)) return cached;
            try
            {
                var assembly = typeof(RiftPulseChatPanel).Assembly;
                using (var stream = assembly.GetManifestResourceStream("RiftPulse.Pcvr.brand-assets." + provider + ".png"))
                {
                    if (stream == null) return null;
                    using (var memory = new MemoryStream())
                    {
                        stream.CopyTo(memory);
                        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!ImageConversion.LoadImage(texture, memory.ToArray(), true))
                        {
                            Destroy(texture);
                            return null;
                        }
                        var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                        sprite.name = "RiftPulse " + provider + " Logo";
                        ProviderLogoSprites[provider] = sprite;
                        return sprite;
                    }
                }
            }
            catch
            {
                // A missing optional provider image should not prevent the chat panel from loading.
                return null;
            }
        }

        private void CreateProviderLogo(RectTransform parent, string provider, float offset)
        {
            var sprite = LoadProviderLogo(provider);
            if (sprite == null) return;
            var iconObject = new GameObject("RiftPulse " + provider + " Platform Logo", typeof(RectTransform), typeof(Image));
            var rect = iconObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-RiftPulseChatPanelPreferences.Padding - offset, -1.5f);
            rect.sizeDelta = new Vector2(3.1f, 3.1f);
            var image = iconObject.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.color = Color.white;
            RiftPulseTextureFactory.ApplyUiMaterial(image);
            iconObject.SetActive(true);
        }

        private bool CreatePanel()
        {
            // BSML FloatingScreen requires its Zenject container before injection.
            if (!RiftPulseBsmlReadiness.IsReady) return false;

            // Do not place the chat panel against the temporary camera pose
            // Beat Saber exposes while the XR tracking origin is initializing.
            if (!RiftPulsePcvrPlacementReadiness.TryGetReadyCamera(out var camera))
                return false;

            RiftPulseChatPanelPreferences.Load();
            var cameraTransform = camera.transform;
            var position = RiftPulseChatPanelPreferences.AnchorPosition(cameraTransform)
                + RiftPulseChatPanelPreferences.HorizontalRight(cameraTransform) * RiftPulseChatPanelPreferences.X
                + Vector3.up * RiftPulseChatPanelPreferences.Y
                + RiftPulseChatPanelPreferences.HorizontalForward(cameraTransform) * RiftPulseChatPanelPreferences.Z;
            // Some PCVR tracking origins are offset from the world floor. Preserve
            // the user's saved X/Z and rotation, but prevent a migrated/saved Y
            // offset from creating the chat surface below the current headset.
            var minimumVisibleCenterY = cameraTransform.position.y - 0.45f;
            if (position.y < minimumVisibleCenterY)
                position.y = minimumVisibleCenterY;
            // Face the headset: screen's front normal must point from panel toward camera.
            var rotation = RiftPulseChatPanelPreferences.GetInitialPanelRotation(cameraTransform, position);
            // Ignore stale absolute world coordinates; headset-relative saved offsets are canonical.
            RiftPulseChatPanelPreferences.SyncPositionFromWorld(position, cameraTransform);

            // FloatingScreen creates a world-space panel with a controller-grabbable handle.
            _panel = FloatingScreen.CreateFloatingScreen(
                new Vector2(RiftPulseChatPanelPreferences.Width, RiftPulseChatPanelPreferences.Height),
                true, position, rotation, 0f, true);
            if (_panel == null) return false;
            RiftPulseChatPanelPreferences.SavePlacementProfile();

            _panel.ShowHandle = RiftPulseChatPanelPreferences.ShowLockIcon;
            _panel.HighlightHandle = RiftPulseChatPanelPreferences.ShowLockIcon;
            // FloatingScreen can be parented beneath a scene-owned canvas. Detach it
            // before persistence so Beat Saber settings/room scene reloads cannot destroy it.
            if (_panel.transform.parent != null)
                _panel.transform.SetParent(null, true);
            DontDestroyOnLoad(_panel.gameObject);

            var root = _panel.GetComponent<RectTransform>();
            // Keep the panel readable while allowing the Beat Saber menu to remain visible behind it.
            ApplyTexturePanelBackgrounds(_panel);
            // Compact black brand bar; the feed owns the rest of the panel.
            var padding = RiftPulseChatPanelPreferences.Padding;
            var headerY = RiftPulseChatPanelPreferences.Height * 0.5f - 3.5f;
            _headerBackground = CreateLockPart(root, "RiftPulse Chat Header Background",
                new Vector2(RiftPulseChatPanelPreferences.Width, 7f), new Vector2(0f, headerY));
            if (_headerBackground != null) RiftPulseTextureFactory.ApplySolidColor(_headerBackground, RiftPulseChatPanelPreferences.HighlightColor, false);
            _headerText = CreatePanelText(root, "RiftPulse PCVR Chat Header",
                new Vector2(0f, headerY),
                new Vector2(Mathf.Max(24f, RiftPulseChatPanelPreferences.Width - 8f), 5.8f),
                3.2f, TextAlignmentOptions.Center);
            _headerText.text = "RiftPulse";
            _headerText.fontStyle = FontStyles.Bold;

            const float providerIconGutter = 4.0f;
            var feedTextWidth = Mathf.Max(24f, RiftPulseChatPanelPreferences.Width - padding * 2f - providerIconGutter);
            _text = CreatePanelText(root, "RiftPulse PCVR Live Chat Feed",
                new Vector2(padding + providerIconGutter * 0.5f, -6f),
                new Vector2(feedTextWidth,
                    Mathf.Max(18f, RiftPulseChatPanelPreferences.Height - 16f - padding * 2f)),
                RiftPulseChatPanelPreferences.TextSize, TextAlignmentOptions.BottomLeft);
            _text.text = "Waiting for live messages...";
            _text.fontStyle = FontStyles.Normal;

            _handleLabel = null;
            _platformMarkParts = null;
            ApplyGrabHandleStyle();
            MarkCurrentPanelPosePersisted();
            return true;
        }

        private void CreatePlatformMark(RectTransform parent)
        {
            _platformMarkParts = new[]
            {
                CreateLockPart(parent, "RiftPulse PCVR Monitor Top", new Vector2(6.5f, 0.8f), Vector2.zero),
                CreateLockPart(parent, "RiftPulse PCVR Monitor Bottom", new Vector2(6.5f, 0.8f), Vector2.zero),
                CreateLockPart(parent, "RiftPulse PCVR Monitor Left", new Vector2(0.8f, 4.3f), Vector2.zero),
                CreateLockPart(parent, "RiftPulse PCVR Monitor Right", new Vector2(0.8f, 4.3f), Vector2.zero),
                CreateLockPart(parent, "RiftPulse PCVR Monitor Stand", new Vector2(0.8f, 1.2f), Vector2.zero),
                CreateLockPart(parent, "RiftPulse PCVR Monitor Foot", new Vector2(3.8f, 0.8f), Vector2.zero)
            };
            UpdatePlatformMarkPosition();
        }

        private void UpdatePlatformMarkPosition()
        {
            if (_platformMarkParts == null || _platformMarkParts.Length != 6) return;
            var markX = -RiftPulseChatPanelPreferences.Width * 0.5f + 8f;
            var markY = RiftPulseChatPanelPreferences.Height * 0.5f - 6f;
            var positions = new[]
            {
                new Vector2(markX, markY + 2.0f), new Vector2(markX, markY - 2.0f),
                new Vector2(markX - 3.2f, markY), new Vector2(markX + 3.2f, markY),
                new Vector2(markX, markY - 3.0f), new Vector2(markX, markY - 3.8f)
            };
            for (var i = 0; i < _platformMarkParts.Length; i++)
            {
                var image = _platformMarkParts[i];
                if (image == null) continue;
                var rect = image.GetComponent<RectTransform>();
                if (rect != null) rect.anchoredPosition = positions[i];
            }
        }

        private static void ApplyTexturePanelBackgrounds(FloatingScreen panel)
        {
            if (panel == null) return;

            // Remove the stock FloatingScreen/HMUI fog or skin surface. Those
            // materials vary by Beat Saber installation and can turn white.
            foreach (var image in panel.GetComponentsInChildren<Image>(true))
            {
                if (image == null) continue;
                var imageName = image.gameObject.name;
                if (imageName.StartsWith("RiftPulse Chat", StringComparison.Ordinal))
                    continue;

                var isStockSurface = image is ImageViewBase ||
                    image.transform == panel.transform ||
                    string.Equals(imageName, "Background", StringComparison.OrdinalIgnoreCase) ||
                    imageName.IndexOf("background", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    imageName.IndexOf("surface", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    imageName.IndexOf("viewport", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isStockSurface) continue;

                image.raycastTarget = false;
                image.enabled = false;
                if (image.transform != panel.transform)
                    image.gameObject.SetActive(false);
            }

            // The background is a RiftPulse-owned RGBA texture, inserted at the
            // back of the hierarchy. Its alpha is baked into the texture pixels.
            var root = panel.GetComponent<RectTransform>();
            var surfaceTransform = root.Find("RiftPulse Chat Panel Surface");
            Image? surfaceImage = surfaceTransform != null
                ? surfaceTransform.GetComponent<Image>()
                : null;
            if (surfaceImage == null)
            {
                var surface = new GameObject(
                    "RiftPulse Chat Panel Surface",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image));
                var rect = surface.GetComponent<RectTransform>();
                rect.SetParent(root, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.localScale = Vector3.one;
                rect.SetAsFirstSibling();
                surfaceImage = surface.GetComponent<Image>();
            }

            RiftPulseTextureFactory.ApplySolidColor(
                surfaceImage, RiftPulseChatPanelPreferences.BackgroundColor, false);
            RiftPulseTextureFactory.ApplyUiMaterialToSubtree(panel.transform);
        }
        private Image CreateLockPart(RectTransform parent, string name, Vector2 size, Vector2 position)
        {
            var partObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = partObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = partObject.GetComponent<Image>();
            RiftPulseTextureFactory.ApplySolidColor(image, new Color(0.91f, 0.95f, 1f, 1f), false);
            return image;
        }

        private void ApplyGrabHandleStyle()
        {
            if (_panel == null) return;
            _panel.ShowHandle = RiftPulseChatPanelPreferences.ShowLockIcon;
            _panel.HighlightHandle = RiftPulseChatPanelPreferences.ShowLockIcon;

            GameObject? handle = null;
            for (var type = _panel.GetType(); type != null && handle == null; type = type.BaseType)
            {
                var field = type.GetField(
                    "handle",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                handle = field?.GetValue(_panel) as GameObject;
            }
            if (handle == null) return;

            // The lock-handle visibility is a user setting; hiding it does not
            // disable the FloatingScreen's controller-drag interaction.
            handle.SetActive(RiftPulseChatPanelPreferences.ShowLockIcon);
            handle.transform.localPosition = new Vector3(0f, -RiftPulseChatPanelPreferences.Height * 0.5f + 2.2f, 0f);
            handle.transform.localRotation = Quaternion.identity;
            handle.transform.localScale = Vector3.one;

            var nativeRenderer = handle.GetComponent<MeshRenderer>();
            if (nativeRenderer != null)
            {
                nativeRenderer.enabled = true;
                nativeRenderer.material.color = Color.white;
            }

            var hitBox = handle.GetComponent<BoxCollider>();
            if (hitBox == null) hitBox = handle.AddComponent<BoxCollider>();
            hitBox.center = Vector3.zero;
            hitBox.size = new Vector3(Mathf.Clamp(RiftPulseChatPanelPreferences.Width * 0.34f, 24f, 42f), 4.5f, 4.5f);
        }

        private void LoadPlacement(ref Vector3 position, ref Quaternion rotation)
        {
            try
            {
                if (!File.Exists(PlacementPath)) return;
                var values = File.ReadAllText(PlacementPath).Split(
                    new[] { ' ', '\r', '\n', '\t' },
                    StringSplitOptions.RemoveEmptyEntries);
                if (values.Length < 7) return;

                var parsed = new float[7];
                for (var i = 0; i < parsed.Length; i++)
                {
                    if (!float.TryParse(values[i], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed[i]))
                        return;
                }

                position = new Vector3(parsed[0], parsed[1], parsed[2]);
                rotation = new Quaternion(parsed[3], parsed[4], parsed[5], parsed[6]);
                var camera = Camera.main;
                if (camera != null)
                {
                    RiftPulseChatPanelPreferences.SyncPositionFromWorld(position, camera.transform);
                    RiftPulseChatPanelPreferences.SavePlacementProfile();
                    RiftPulsePcvrConfigStore.CleanupLegacyChatWorldPose();
                }
                // Migrate the saved world position into the editable headset-relative X/Y/Z values.
            }
            catch { }
        }

        internal void PersistCurrentPlacement(bool force = false)
        {
            SavePlacement(force);
        }

        private void MarkCurrentPanelPosePersisted()
        {
            if (_panel == null)
            {
                _hasPersistedPanelPose = false;
                return;
            }
            _lastPersistedPanelPosition = _panel.ScreenPosition;
            _lastPersistedPanelRotation = _panel.ScreenRotation;
            _hasPersistedPanelPose = true;
        }

        private void SavePlacement(bool force = false)
        {
            if (_panel == null) return;
            var position = _panel.ScreenPosition;
            var rotation = _panel.ScreenRotation;
            if (!_hasPersistedPanelPose)
            {
                MarkCurrentPanelPosePersisted();
                return;
            }

            var positionDelta = position - _lastPersistedPanelPosition;
            var positionChanged = positionDelta.sqrMagnitude >= 0.000025f; // 5 mm
            var rotationChanged = Quaternion.Angle(rotation, _lastPersistedPanelRotation) >= 0.5f;
            if (!positionChanged && !rotationChanged) return;

            var now = Time.realtimeSinceStartup;
            if (!force && now < _nextPosePersistAt) return;
            var camera = Camera.main;
            if (camera == null) return;

            // Persist the user's controller-dragged pose relative to the headset at
            // the time of the move. Do not run this against a stationary screen when
            // the player simply turns or walks around.
            RiftPulseChatPanelPreferences.SyncPositionFromWorld(position, camera.transform);
            RiftPulseChatPanelPreferences.SaveRotationOffset(
                rotation, RiftPulseChatPanelPreferences.GetEnvironmentRotation(camera.transform));
            RiftPulseChatPanelPreferences.SavePlacementProfile();
            _lastPersistedPanelPosition = position;
            _lastPersistedPanelRotation = rotation;
            _nextPosePersistAt = now + 0.25f;
        }

        private void OnApplicationQuit()
        {
            SavePlacement(force: true);
        }

        private void OnDestroy()
        {
            SavePlacement(force: true);
        }

        private void DestroyPanel(bool savePlacement)
        {
            if (_panel == null) return;
            if (savePlacement) SavePlacement(force: true);
            Destroy(_panel.gameObject);
            _panel = null;
            _headerBackground = null;
            _headerText = null;
            _text = null;
            _handleLabel = null;
        }

        private static int FindMatchingArrayEnd(string json, int start)
        {
            if (start < 0 || start >= json.Length || json[start] != '[') return -1;
            var depth = 0;
            var inString = false;
            var escaped = false;
            for (var i = start; i < json.Length; i++)
            {
                var ch = json[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (ch == '\\') escaped = true;
                    else if (ch == '"') inString = false;
                    continue;
                }
                if (ch == '"') inString = true;
                else if (ch == '[') depth++;
                else if (ch == ']' && --depth == 0) return i;
            }
            return -1;
        }
        private static int FindMatchingObjectEnd(string json, int start)
        {
            if (start < 0 || start >= json.Length || json[start] != '{') return -1;
            var depth = 0;
            var inString = false;
            var escaped = false;
            for (var i = start; i < json.Length; i++)
            {
                var ch = json[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (ch == '\\') escaped = true;
                    else if (ch == '"') inString = false;
                    continue;
                }
                if (ch == '"') inString = true;
                else if (ch == '{') depth++;
                else if (ch == '}' && --depth == 0) return i;
            }
            return -1;
        }
        private static string ProviderBadge(string provider)
        {
            var color = provider == "twitch" ? "#A78BFA" : provider == "youtube" ? "#FF5D68" : provider == "tiktok" ? "#E7EDF5" : "#94A3B8";
            // Platform glyphs are encoded as Unicode escapes for source portability.
            var mark = provider == "twitch" ? "\u25A3" : provider == "youtube" ? "\u25B6" : provider == "tiktok" ? "\u266B" : "\u2022";
            return "<mark=" + color + "><color=#FFFFFF><b> " + mark + " </b></color></mark> ";
        }

        private static string ChatterNameColor(string sender)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (var character in sender.ToLowerInvariant())
                    hash = (hash ^ character) * 16777619;
                var palette = new[] { "#66D9EF", "#F6C85F", "#9C8CFF", "#5DD39E", "#F28EAD", "#76B7B2", "#D7A6F5", "#FFA66B" };
                return palette[hash % (uint)palette.Length];
            }
        }

        private static bool ShouldDisplayEvent(string eventKind)
        {
            switch ((eventKind ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "follow":
                case "follower":
                    return RiftPulseChatPanelPreferences.ShowFollowEvents;
                case "subscription":
                case "subscribe":
                case "subscriber":
                case "member_join":
                case "gift":
                case "gift_sub":
                    return RiftPulseChatPanelPreferences.ShowSubscriptionEvents;
                case "bits":
                case "cheer":
                case "cheering":
                    return RiftPulseChatPanelPreferences.ShowBitsCheeringEvents;
                case "channel_points":
                case "channel_point":
                case "channel_point_redemption":
                case "points":
                    return RiftPulseChatPanelPreferences.ShowChannelPointsEvent;
                default:
                    return true;
            }
        }

        private static bool IsCommandMessage(string message)
        {
            var trimmed = (message ?? string.Empty).TrimStart();
            return trimmed.StartsWith("!") || trimmed.StartsWith("/");
        }

        private static bool IsModerationKey(string message)
        {
            var firstToken = (message ?? string.Empty).Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (firstToken.Length == 0) return false;
            foreach (var key in RiftPulseChatPanelPreferences.ModerationKeys)
                if (!string.IsNullOrWhiteSpace(key) && string.Equals(firstToken[0], key.Trim(), StringComparison.OrdinalIgnoreCase))
                    return true;

            // The configured BSR command is user-editable, so protect the active
            // command rather than only the original !bsr default.
            var configuredBsrCommand = RiftPulsePairingViewController.BsrCommand;
            return !string.IsNullOrWhiteSpace(configuredBsrCommand) &&
                string.Equals(firstToken[0], configuredBsrCommand.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatFeedEntry(string provider, string eventKind, string sender, string message, bool moderator)
        {
            var safeSender = Escape(sender, 28);
            var safeMessage = Escape(message, 4096);
            var moderatorBadge = moderator
                ? "<mark=#D6B45D><color=#111111><b> MOD </b></color></mark> "
                : string.Empty;
            var nameColor = RiftPulseChatPanelPreferences.NameColorMode == 1
                ? ChatterNameColor(sender)
                : RiftPulseChatPanelPreferences.ShowPlatformOriginColor
                    ? "#" + ColorUtility.ToHtmlStringRGB(RiftPulseChatPanelPreferences.GetProviderColor(provider))
                    : "#" + ColorUtility.ToHtmlStringRGB(RiftPulseChatPanelPreferences.TextColor);
            var messageColor = ColorUtility.ToHtmlStringRGB(RiftPulseChatPanelPreferences.TextColor);
            if (string.IsNullOrEmpty(eventKind))
                return moderatorBadge + "<color=" + nameColor + "><b>" + safeSender + ":</b></color> <color=#" + messageColor + "><b>" + safeMessage + "</b></color>\n";

            var label = eventKind == "follow" ? "Follow"
                : eventKind == "subscription" ? "Membership"
                : eventKind == "gift" ? "Gift"
                : eventKind == "bits" ? "Bits"
                : eventKind == "super_chat" ? "Super Chat"
                : eventKind == "donation" ? "Donation"
                : eventKind == "like" ? "Like"
                : eventKind == "share" ? "Share"
                : eventKind == "raid" ? "Raid"
                : eventKind == "member_join" ? "Member joined" : "Stream event";
            var accent = eventKind == "ping"
                ? "#" + ColorUtility.ToHtmlStringRGBA(RiftPulseChatPanelPreferences.PingColor)
                : "#" + ColorUtility.ToHtmlStringRGBA(RiftPulseChatPanelPreferences.HighlightColor);
            var eventTextColor = ColorUtility.ToHtmlStringRGB(RiftPulseChatPanelPreferences.TextColor);
            return moderatorBadge + "<mark=" + accent + "><color=#FFFFFF><b> " + label + " </b></color></mark> "
                + "<color=" + nameColor + "><b>" + safeSender + ":</b></color> <color=#" + eventTextColor + "><b>" + safeMessage + "</b></color>\n";
        }

        private void ClearMessageLogoImages()
        {
            foreach (var image in _messageLogoImages)
                if (image != null) Destroy(image.gameObject);
            _messageLogoImages.Clear();
        }

        private void CreateMessageLogo(RectTransform parent, string provider, float centerY)
        {
            var sprite = LoadProviderLogo(provider);
            if (sprite == null || _text == null) return;
            var iconObject = new GameObject("RiftPulse " + provider + " Chat Message Logo", typeof(RectTransform), typeof(Image));
            var rect = iconObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            var feedRect = _text.GetComponent<RectTransform>();
            var leftEdge = feedRect.anchoredPosition.x - feedRect.sizeDelta.x * 0.5f;
            rect.anchoredPosition = new Vector2(leftEdge - 1.7f, centerY);
            rect.sizeDelta = new Vector2(3.2f, 3.2f);
            var image = iconObject.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;
            RiftPulseTextureFactory.ApplyUiMaterial(image);
            iconObject.SetActive(true);
            _messageLogoImages.Add(image);
        }

        private void RenderFeed(string? json, bool force = false)
        {
            json ??= string.Empty;
            // The device endpoint is polled on a timer. If its feed has not changed,
            // avoid clearing/recreating every message logo and rebuilding TMP text.
            if (!force && string.Equals(_lastRenderedFeedJson, json, StringComparison.Ordinal)) return;
            _lastFeedJson = json;
            _lastRenderedFeedJson = json;
            RiftPulseModuleRegistry.Audio?.ProcessFeed(json);
            var enabledMatch = Regex.Match(json, "\\\"chatEnabled\\\"\\s*:\\s*(true|false)");
            _chatEnabled = RiftPulseChatPanelPreferences.Enabled &&
                (!enabledMatch.Success || enabledMatch.Groups[1].Value == "true");
            if (_panel != null) _panel.gameObject.SetActive(_chatEnabled && _panelOpenRequested);
            if (_text == null) return;
            _text.gameObject.SetActive(true);
            _text.enabled = true;
            ClearMessageLogoImages();
            if (!_chatEnabled) return;

            var total = "-";
            var viewerMatch = Regex.Match(json, "\\\"total\\\"\\s*:\\s*(null|[0-9]+)");
            if (viewerMatch.Success && viewerMatch.Groups[1].Value != "null")
                total = viewerMatch.Groups[1].Value;
            if (_headerText != null)
                _headerText.text = RiftPulseChatPanelPreferences.ShowViewerCount && total != "-"
                    ? "RiftPulse  /  " + total + " VIEWERS" : "RiftPulse";

            var output = new StringBuilder();
            var messageIconRows = new List<Tuple<string, int, int>>();

            JArray? messageArray = null;
            try
            {
                messageArray = JObject.Parse(json)["messages"] as JArray;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] Could not parse the PCVR chat feed JSON: " + exception.Message);
            }

            if (messageArray != null)
            {
                var chatEntries = new List<Tuple<DateTime, string, string, int>>();
                foreach (var token in messageArray.OfType<JObject>())
                {
                    // Parse the JSON object directly: nested badges and escaped message text
                    // must not cause a valid live message to be skipped by raw-text scanning.
                    var sender = token.Value<string>("displayName")
                        ?? token.Value<string>("senderName")
                        ?? token.Value<string>("actorName")
                        ?? string.Empty;
                    var message = token.Value<string>("text")
                        ?? token.Value<string>("message")
                        ?? string.Empty;
                    var timestamp = token.Value<string>("receivedAt")
                        ?? token.Value<string>("sentAt")
                        ?? string.Empty;
                    if (sender.Length == 0 || message.Length == 0) continue;

                    DateTime messageTime;
                    if (!DateTime.TryParse(timestamp, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out messageTime))
                        messageTime = DateTime.UtcNow;

                    var provider = token.Value<string>("provider") ?? string.Empty;
                    var eventKind = token.Value<string>("eventKind") ?? string.Empty;
                    var badges = token["badges"] as JObject;
                    var isModerator = token.Value<bool?>("moderator") == true
                        || badges?.Value<bool?>("moderator") == true;
                    var isBroadcaster = token.Value<bool?>("broadcaster") == true
                        || token.Value<bool?>("isBroadcaster") == true;

                    if (!string.IsNullOrEmpty(eventKind) && !ShouldDisplayEvent(eventKind)) continue;
                    if (IsCommandMessage(message) && !IsModerationKey(message))
                    {
                        if (isBroadcaster && RiftPulseChatPanelPreferences.FilterBroadcasterCommands) continue;
                        if (!isBroadcaster && !isModerator && RiftPulseChatPanelPreferences.FilterViewersCommands) continue;
                    }

                    var entry = FormatFeedEntry(provider, eventKind, sender, message, isModerator);
                    var feedWidth = Mathf.Max(22f, RiftPulseChatPanelPreferences.Width
                        - RiftPulseChatPanelPreferences.Padding * 2f - 3.4f);
                    var charsPerLine = Mathf.Max(22f, feedWidth * 0.62f
                        / Mathf.Max(1f, RiftPulseChatPanelPreferences.TextSize / 3.5f));
                    var contentLength = sender.Length + message.Length + 22 + eventKind.Length + (isModerator ? 5 : 0);
                    var estimatedLines = Mathf.Max(1, Mathf.CeilToInt(contentLength / charsPerLine));
                    chatEntries.Add(Tuple.Create(messageTime, provider, entry, estimatedLines));
                }

                chatEntries.Sort((left, right) => left.Item1.CompareTo(right.Item1));
                if (chatEntries.Count > 10) chatEntries.RemoveRange(0, chatEntries.Count - 10);
                var innerHeight = Mathf.Max(1f, RiftPulseChatPanelPreferences.Height
                    - 16f - RiftPulseChatPanelPreferences.Padding * 2f);
                var availableLines = Mathf.Max(1f, innerHeight
                    / Mathf.Max(1.4f, RiftPulseChatPanelPreferences.TextSize * 1.2f));
                var usedLines = 0;
                var firstVisible = chatEntries.Count;
                for (var i = chatEntries.Count - 1; i >= 0; i--)
                {
                    var entryLines = Math.Max(1, chatEntries[i].Item4);
                    if (usedLines > 0 && usedLines + entryLines > availableLines) break;
                    usedLines += entryLines;
                    firstVisible = i;
                }
                if (firstVisible > 0) chatEntries.RemoveRange(0, firstVisible);
                if (RiftPulseChatPanelPreferences.ReverseChatOrder) chatEntries.Reverse();

                var sourceCharacterOffset = 0;
                foreach (var entry in chatEntries)
                {
                    var start = sourceCharacterOffset;
                    sourceCharacterOffset += entry.Item3.Length;
                    messageIconRows.Add(Tuple.Create(entry.Item2, start, sourceCharacterOffset));
                    output.Append(entry.Item3);
                }
                if (chatEntries.Count == 0) output.AppendLine("Waiting for live messages...");
            }
            else
            {
                output.AppendLine("Chat feed response is missing its messages list.");
            }

            _text.text = output.ToString();
            _text.color = RiftPulseChatPanelPreferences.TextColor;

            // Place each provider mark from TextMeshPro's measured line metrics.
            // This keeps logos centered against the rendered sender line across fonts,
            // wrapping, custom text sizes, and the different Beat Saber UI scales.
            if (_panel != null && messageIconRows.Count > 0)
            {
                _text.ForceMeshUpdate(true, false);
                var textInfo = _text.textInfo;
                var feedRect = _text.GetComponent<RectTransform>();
                var root = _panel.GetComponent<RectTransform>();
                if (textInfo != null && feedRect != null && root != null)
                {
                    foreach (var row in messageIconRows)
                    {
                        if (!RiftPulseChatPanelPreferences.ShowPlatformOriginColor) break;
                        var lineIndex = -1;
                        for (var characterIndex = 0; characterIndex < textInfo.characterCount; characterIndex++)
                        {
                            var character = textInfo.characterInfo[characterIndex];
                            if (character.index < row.Item2) continue;
                            if (character.index >= row.Item3) break;
                            lineIndex = character.lineNumber;
                            break;
                        }

                        if (lineIndex < 0 || lineIndex >= textInfo.lineCount) continue;
                        var line = textInfo.lineInfo[lineIndex];
                        var iconCenterY = feedRect.anchoredPosition.y + (line.ascender + line.descender) * 0.5f;
                        CreateMessageLogo(root, row.Item1, iconCenterY);
                    }
                }
            }
        }

        private static string ReadString(string json, string key)
        {
            var pattern = "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"";
            var match = Regex.Match(json, pattern);
            if (!match.Success) return string.Empty;
            return match.Groups[1].Value
                .Replace("\\n", " ").Replace("\\r", " ").Replace("\\t", " ")
                .Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        private static string Escape(string value, int maxLength)
        {
            if (value.Length > maxLength) value = value.Substring(0, maxLength);
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                .Replace("\r", " ").Replace("\n", " ");
        }
    }
}
