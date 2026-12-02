using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage.FloatingScreen;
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
    internal static class RiftPulsePcvrPaths
    {
        private static string GameRoot
        {
            get
            {
                try
                {
                    var dataPath = Application.dataPath;
                    if (!string.IsNullOrWhiteSpace(dataPath))
                    {
                        var dataDirectory = Directory.GetParent(dataPath);
                        if (dataDirectory != null) return dataDirectory.FullName;
                    }
                }
                catch { }
                return Environment.CurrentDirectory;
            }
        }

        private static string UserDataDirectory =>
            Path.Combine(GameRoot, "UserData", "RiftPulse");

        internal static string LegacyDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RiftPulse");

        internal static string GetPath(string fileName, params string[] legacyFileNames)
        {
            Directory.CreateDirectory(UserDataDirectory);
            var destination = Path.Combine(UserDataDirectory, fileName);
            if (File.Exists(destination)) return destination;

            try
            {
                var legacyDirectory = LegacyDirectory;
                var candidates = new string[1 + (legacyFileNames?.Length ?? 0)];
                candidates[0] = fileName;
                if (legacyFileNames != null)
                    Array.Copy(legacyFileNames, 0, candidates, 1, legacyFileNames.Length);

                foreach (var candidate in candidates)
                {
                    if (string.IsNullOrWhiteSpace(candidate)) continue;
                    var source = Path.Combine(legacyDirectory, candidate);
                    if (!File.Exists(source)) continue;
                    File.Copy(source, destination, false);
                    break;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return destination;
        }
    }

    internal static class RiftPulseChatPanelPreferences
    {
        private static bool _loaded;
        private static bool _profileInitialized;
        private static bool _activeGameplayProfile;
        private static bool? _settingsProfileOverride;
        private static float _x = 0f;
        private static float _y = 2.05f;
        private static float _z = 2.35f;
        private static float _width = 116f;
        private static float _height = 100f;
        private static float _textSize = 3.5f;
        private static float _padding = 5f;
        private static int _nameColorMode;
        private static Color _twitchColor = new Color(0.66f, 0.28f, 1f, 1f);
        private static Color _tiktokColor = new Color(0.96f, 0.97f, 1f, 1f);
        private static Color _youtubeColor = new Color(1f, 0.20f, 0.20f, 1f);
        private static float _rotationX;
        private static float _rotationY = 180f;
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
        internal static Color GetProviderColor(string provider) =>
            provider.Equals("twitch", StringComparison.OrdinalIgnoreCase) ? TwitchColor :
            provider.Equals("youtube", StringComparison.OrdinalIgnoreCase) ? YouTubeColor :
            provider.Equals("tiktok", StringComparison.OrdinalIgnoreCase) ? TikTokColor : Color.white;
        internal static bool CurrentIsGameplayScene => IsGameplayScene();
        internal static string NameColorModeLabel => NameColorMode == 0 ? "PLATFORM COLORS" : "CHATTER COLORS";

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

        private static void SavePlacementProfile()
        {
            try
            {
                File.WriteAllLines(ProfilePath(_activeGameplayProfile), new[] {
                    _x.ToString("R", CultureInfo.InvariantCulture), _y.ToString("R", CultureInfo.InvariantCulture),
                    _z.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.x.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.y.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.z.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.w.ToString("R", CultureInfo.InvariantCulture),
                    _hasSavedRotationOffset ? "1" : "0",
                    _rotationX.ToString("R", CultureInfo.InvariantCulture),
                    _rotationY.ToString("R", CultureInfo.InvariantCulture),
                    _rotationZ.ToString("R", CultureInfo.InvariantCulture),
                    _width.ToString("R", CultureInfo.InvariantCulture),
                    _height.ToString("R", CultureInfo.InvariantCulture)
                });
            }
            catch { }
        }

        private static void LoadPlacementProfile()
        {
            var path = ProfilePath(_activeGameplayProfile);
            if (!File.Exists(path)) { SavePlacementProfile(); return; }
            try
            {
                var values = File.ReadAllLines(path);
                float parsed;
                if (values.Length >= 3)
                {
                    if (float.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _x = Mathf.Clamp(parsed, -5f, 5f);
                    if (float.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _y = Mathf.Clamp(parsed, -4f, 4f);
                    if (float.TryParse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _z = Mathf.Clamp(parsed, 0.3f, 8f);
                }
                if (values.Length >= 8 && float.TryParse(values[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var qx) &&
                    float.TryParse(values[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var qy) &&
                    float.TryParse(values[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var qz) &&
                    float.TryParse(values[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var qw))
                {
                    _savedRotationOffset = new Quaternion(qx, qy, qz, qw);
                    _hasSavedRotationOffset = values[7] == "1";
                }
                if (values.Length >= 11)
                {
                    if (float.TryParse(values[8], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _rotationX = Mathf.Clamp(parsed, -180f, 180f);
                    if (float.TryParse(values[9], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _rotationY = Mathf.Clamp(parsed, 0f, 360f);
                    if (float.TryParse(values[10], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _rotationZ = Mathf.Clamp(parsed, -180f, 180f);
                }
                if (values.Length >= 13)
                {
                    if (float.TryParse(values[11], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _width = Mathf.Clamp(parsed, 60f, 240f);
                    if (float.TryParse(values[12], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _height = Mathf.Clamp(parsed, 40f, 180f);
                }

                // Migrate only untouched legacy defaults. Custom positions, sizes, and rotations survive.
                var legacyDefault =
                    (Mathf.Abs(_x) < 0.0001f && Mathf.Abs(_y - 1.1f) < 0.0001f && Mathf.Abs(_z - 2.25f) < 0.0001f) ||
                    (Mathf.Abs(_x) < 0.0001f && Mathf.Abs(_y) < 0.0001f && Mathf.Abs(_z - 2.15f) < 0.0001f) ||
                    (Mathf.Abs(_x - 0.72f) < 0.0001f && Mathf.Abs(_y + 0.12f) < 0.0001f && Mathf.Abs(_z - 2.15f) < 0.0001f);
                var defaultRotation = Mathf.Abs(_rotationX) < 0.001f &&
                    Mathf.Abs(_rotationY - 180f) < 0.001f && Mathf.Abs(_rotationZ) < 0.001f &&
                    !_hasSavedRotationOffset;
                if (legacyDefault && defaultRotation)
                {
                    _x = 0f;
                    _y = 2.05f;
                    _z = 2.35f;
                    SavePlacementProfile();
                }
            }
            catch { }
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
            SavePlacementProfile();
            _activeGameplayProfile = gameplay;
            _x = 0f; _y = 2.05f; _z = 2.35f;
            _width = 116f; _height = 100f;
            _savedRotationOffset = Quaternion.identity; _hasSavedRotationOffset = false;
            _rotationX = 0f; _rotationY = 180f; _rotationZ = 0f;
            LoadPlacementProfile();
            SaveFile();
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
            var forward = cameraTransform.forward;
            forward.y = 0f;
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
            if (!_profileInitialized)
            {
                _activeGameplayProfile = IsGameplayScene();
                _profileInitialized = true;
            }
            try
            {
                if (!File.Exists(SettingsPath)) { LoadPlacementProfile(); return; }
                var values = File.ReadAllLines(SettingsPath);
                if (values.Length >= 5)
                {
                    float parsed;
                    if (float.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _x = Mathf.Clamp(parsed, -5f, 5f);
                    if (float.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _y = Mathf.Clamp(parsed, -4f, 4f);
                    if (float.TryParse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _z = Mathf.Clamp(parsed, 0.3f, 8f);
                    if (float.TryParse(values[3], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _width = Mathf.Clamp(parsed, 60f, 240f);
                    if (float.TryParse(values[4], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _height = Mathf.Clamp(parsed, 40f, 180f);
                    if (values.Length >= 11 && (values[10] == "2" || values[10] == "3" || values[10] == "4"))
                    {
                        var rotationValues = new float[4];
                        var validRotation = true;
                        for (var i = 0; i < 4; i++)
                            validRotation &= float.TryParse(values[i + 5], NumberStyles.Float, CultureInfo.InvariantCulture, out rotationValues[i]);
                        if (validRotation)
                        {
                            _savedRotationOffset = new Quaternion(rotationValues[0], rotationValues[1], rotationValues[2], rotationValues[3]);
                            _hasSavedRotationOffset = values[9] == "1";
                            // Frame 2 stored offsets relative to headset yaw. Frame 3
                            // adds a default 180-degree visible-face correction.
                            if (values[10] == "2" && _hasSavedRotationOffset)
                                _savedRotationOffset = Quaternion.Inverse(Quaternion.Euler(0f, 180f, 0f)) * _savedRotationOffset;
                        }
                    }
                    else
                    {
                        _savedRotationOffset = Quaternion.identity;
                        _hasSavedRotationOffset = false;
                    }
                    if (values.Length >= 17)
                    {
                        if (float.TryParse(values[11], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _textSize = Mathf.Clamp(parsed, 1.5f, 7f);
                        if (float.TryParse(values[12], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _padding = Mathf.Clamp(parsed, 0f, 18f);
                        if (int.TryParse(values[13], out var mode)) _nameColorMode = Mathf.Clamp(mode, 0, 1);
                        if (float.TryParse(values[14], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _rotationX = Mathf.Clamp(parsed, -180f, 180f);
                        if (float.TryParse(values[15], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _rotationY = Mathf.Clamp(parsed, 0f, 360f);
                        if (float.TryParse(values[16], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _rotationZ = Mathf.Clamp(parsed, -180f, 180f);
                    }
                    if (values.Length >= 26 && values[10] == "4")
                    {
                        if (float.TryParse(values[17], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _twitchColor.r = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[18], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _twitchColor.g = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[19], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _twitchColor.b = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[20], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _tiktokColor.r = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[21], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _tiktokColor.g = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[22], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _tiktokColor.b = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[23], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _youtubeColor.r = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[24], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _youtubeColor.g = Mathf.Clamp01(parsed);
                        if (float.TryParse(values[25], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) _youtubeColor.b = Mathf.Clamp01(parsed);
                    }
                    // 0.3.1's initial defaults were slightly off-centre. Migrate only
                    // that untouched legacy default; preserve any other saved user pose.
                    if ((Mathf.Abs(_x - 0.72f) < 0.0001f &&
                         Mathf.Abs(_y + 0.12f) < 0.0001f &&
                         Mathf.Abs(_z - 2.15f) < 0.0001f) ||
                        (Mathf.Abs(_x) < 0.0001f &&
                         Mathf.Abs(_y) < 0.0001f &&
                         Mathf.Abs(_z - 2.15f) < 0.0001f))
                    {
                        _x = 0f;
                        _y = 2.05f;
                        _z = 2.35f;
                        _rotationX = 0f;
                        _rotationY = 180f;
                        _rotationZ = 0f;
                        _hasSavedRotationOffset = false;
                        SaveFile();
                    }
                }
                LoadPlacementProfile();
            }
            catch (Exception) { LoadPlacementProfile(); /* Keep safe defaults when settings cannot be read. */ }
        }

        internal static void SetX(float value) { Load(); _x = Mathf.Clamp(value, -5f, 5f); SaveAndApply(); }
        internal static void SetY(float value) { Load(); _y = Mathf.Clamp(value, -4f, 4f); SaveAndApply(); }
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
        internal static void SetRotationX(float value) { Load(); _rotationX = Mathf.Clamp(value, -180f, 180f); _rotationChanged = true; SaveAndApply(); }
        internal static void SetRotationY(float value) { Load(); _rotationY = Mathf.Clamp(value, 0f, 360f); _rotationChanged = true; SaveAndApply(); }
        internal static void SetRotationZ(float value) { Load(); _rotationZ = Mathf.Clamp(value, -180f, 180f); _rotationChanged = true; SaveAndApply(); }
        internal static void ToggleNameColorMode() { Load(); _nameColorMode = _nameColorMode == 0 ? 1 : 0; SaveFile(); if (RiftPulseChatPanel.Instance != null) RiftPulseChatPanel.Instance.ReapplyLastFeed(); }

        internal static bool ConsumeRotationChanged() { var changed = _rotationChanged; _rotationChanged = false; return changed; }

        private static Quaternion ConfiguredRotation =>
            Quaternion.Euler(_rotationX, _rotationY, _rotationZ);

        internal static Quaternion GetInitialPanelRotation(Transform cameraTransform, Vector3 panelPosition)
        {
            Load();
            var baseRotation = HorizontalCameraRotation(cameraTransform) * ConfiguredRotation;
            return _hasSavedRotationOffset ? baseRotation * _savedRotationOffset : baseRotation;
        }

        internal static void SaveRotationOffset(Quaternion worldRotation, Quaternion referenceCameraRotation)
        {
            Load();
            var baseRotation = referenceCameraRotation * ConfiguredRotation;
            _savedRotationOffset = Quaternion.Inverse(baseRotation) * worldRotation;
            _hasSavedRotationOffset = true;
            SaveFile();
            SavePlacementProfile();
        }

        internal static void ResetForRecenter()
        {
            Load();
            _x = 0f;
            _y = 2.05f;
            _z = 2.35f;
            _rotationX = 0f;
            _rotationY = 180f;
            _rotationZ = 0f;
            _savedRotationOffset = Quaternion.identity;
            _hasSavedRotationOffset = false;
            SaveFile();
            SavePlacementProfile();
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
            _y = Mathf.Clamp(delta.y, -4f, 4f);
            _z = Mathf.Clamp(Vector3.Dot(delta, HorizontalForward(cameraTransform)), 0.3f, 8f);
            SaveFile();
            SavePlacementProfile();
        }

        private static void SaveFile()
        {
            try
            {
                File.WriteAllLines(SettingsPath, new[] {
                    _x.ToString("R", CultureInfo.InvariantCulture),
                    _y.ToString("R", CultureInfo.InvariantCulture),
                    _z.ToString("R", CultureInfo.InvariantCulture),
                    _width.ToString("R", CultureInfo.InvariantCulture),
                    _height.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.x.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.y.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.z.ToString("R", CultureInfo.InvariantCulture),
                    _savedRotationOffset.w.ToString("R", CultureInfo.InvariantCulture),
                    _hasSavedRotationOffset ? "1" : "0",
                    "4",
                    _textSize.ToString("R", CultureInfo.InvariantCulture),
                    _padding.ToString("R", CultureInfo.InvariantCulture),
                    _nameColorMode.ToString(CultureInfo.InvariantCulture),
                    _rotationX.ToString("R", CultureInfo.InvariantCulture),
                    _rotationY.ToString("R", CultureInfo.InvariantCulture),
                    _rotationZ.ToString("R", CultureInfo.InvariantCulture),
                    _twitchColor.r.ToString("R", CultureInfo.InvariantCulture),
                    _twitchColor.g.ToString("R", CultureInfo.InvariantCulture),
                    _twitchColor.b.ToString("R", CultureInfo.InvariantCulture),
                    _tiktokColor.r.ToString("R", CultureInfo.InvariantCulture),
                    _tiktokColor.g.ToString("R", CultureInfo.InvariantCulture),
                    _tiktokColor.b.ToString("R", CultureInfo.InvariantCulture),
                    _youtubeColor.r.ToString("R", CultureInfo.InvariantCulture),
                    _youtubeColor.g.ToString("R", CultureInfo.InvariantCulture),
                    _youtubeColor.b.ToString("R", CultureInfo.InvariantCulture)
                });
            }
            catch (Exception) { }
        }

        private static void SaveAndApply()
        {
            SaveFile();
            SavePlacementProfile();
            RiftPulseChatPanel.ApplyPreferences();
        }
    }

    /// <summary>
    /// A genuine world-space BSML screen. The built-in grab handle lets VR
    /// controllers move it around the play space; it is never parented to Camera.
    /// </summary>
    internal sealed class RiftPulseChatPanel : MonoBehaviour
    {
        private const string FeedUrl = "https://app.riftpulse.me/api/v1/device/chat/panel";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private static RiftPulseChatPanel? _instance;
        internal static RiftPulseChatPanel? Instance => _instance;

        private FloatingScreen? _panel;
        private Image? _headerBackground;
        private TextMeshProUGUI? _headerText;
        private TextMeshProUGUI? _text;
        private TextMeshProUGUI? _handleLabel;
        private Image[]? _platformMarkParts;
        private readonly List<Image> _messageLogoImages = new List<Image>();
        private static Sprite? _whiteSprite;
        private static readonly Dictionary<string, Sprite> ProviderLogoSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private bool _requestInFlight;
        private bool _moveRequested;
        private bool _hasPersistedPanelPose;
        private Vector3 _lastPersistedPanelPosition;
        private Quaternion _lastPersistedPanelRotation = Quaternion.identity;
        private float _nextPosePersistAt;
        private bool _chatEnabled = true;
        private readonly ConcurrentQueue<Action> _pendingUiActions = new ConcurrentQueue<Action>();
        private float _nextPollAt;
        private string _sessionStartedAtUtc = string.Empty;
        private string _lastFeedJson = string.Empty;

        internal void ReapplyLastFeed()
        {
            if (!string.IsNullOrEmpty(_lastFeedJson))
                _pendingUiActions.Enqueue(() => RenderFeed(_lastFeedJson));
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
        }

        public static void Shutdown()
        {
            if (_instance == null) return;
            _instance.DestroyPanel(savePlacement: true);
            Destroy(_instance.gameObject);
            _instance = null;
        }

        public static void RequestReposition()
        {
            if (_instance == null) return;
            RiftPulseChatPanelPreferences.ResetForRecenter();
            _instance._moveRequested = true;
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
                else if (activeCameraTransform != null)
                    RiftPulseChatPanelPreferences.SaveRotationOffset(
                        _panel.ScreenRotation, RiftPulseChatPanelPreferences.HorizontalCameraRotation(activeCameraTransform));
                else if (captured)
                    RiftPulseChatPanelPreferences.SaveRotationOffset(
                        _panel.ScreenRotation, RiftPulseChatPanelPreferences.CapturedSettingsCameraRotation);
            }
            _panel.ScreenSize = new Vector2(RiftPulseChatPanelPreferences.Width, RiftPulseChatPanelPreferences.Height);
            // Keep the see-through surface after live width/height changes as well as initial creation.
            ApplyTransparentPanelBackgrounds(_panel);
            if (_text != null) { _text.fontSize = RiftPulseChatPanelPreferences.TextSize; _text.fontStyle = FontStyles.Normal; }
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
            RiftPulseAudioRuntime.Update();
            if (RiftPulseChatPanelPreferences.RefreshPlacementProfile())
            {
                DestroyPanel(savePlacement: false);
                _nextPollAt = 0f;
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

            if (_panel == null && !CreatePanel()) return;
            if (_panel != null && _panel.gameObject.activeSelf != _chatEnabled)
                _panel.gameObject.SetActive(_chatEnabled);

            // Only a world-space panel transform change indicates a controller drag.
            // Head movement alone does not alter ScreenPosition, so it cannot overwrite X/Y/Z.
            SavePlacement();

            if (Time.realtimeSinceStartup >= _nextPollAt && !_requestInFlight)
            {
                _nextPollAt = Time.realtimeSinceStartup + 3.0f;
                _ = RefreshFeed();
            }

        }

        internal static TMP_FontAsset? ResolvePanelFont()
        {
            // Prefer a neutral, high-legibility sans-serif when the game has one
            // loaded; fall back to Beat Saber's default TMP asset on every version.
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            // Prefer Roboto/Noto Sans for a clean, modern chat appearance.
            var preferredFamilies = new[] { "roboto", "noto sans", "arial", "liberation" };
            for (var family = 0; family < preferredFamilies.Length; family++)
            {
                for (var i = 0; i < fonts.Length; i++)
                {
                    if (fonts[i] == null) continue;
                    if (fonts[i].name.IndexOf(preferredFamilies[family], StringComparison.OrdinalIgnoreCase) >= 0)
                        return fonts[i];
                }
            }
            var font = TMP_Settings.defaultFontAsset;
            if (font != null) return font;
            for (var i = 0; i < fonts.Length; i++)
                if (fonts[i] != null) return fonts[i];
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
            catch (Exception ex)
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
            iconObject.SetActive(true);
        }

        private bool CreatePanel()
        {
            var camera = Camera.main;
            if (camera == null) return false;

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

            _panel.ShowHandle = true;
            _panel.HighlightHandle = true;
            // FloatingScreen can be parented beneath a scene-owned canvas. Detach it
            // before persistence so Beat Saber settings/room scene reloads cannot destroy it.
            if (_panel.transform.parent != null)
                _panel.transform.SetParent(null, true);
            DontDestroyOnLoad(_panel.gameObject);

            var root = _panel.GetComponent<RectTransform>();
            // Keep the panel readable while allowing the Beat Saber menu to remain visible behind it.
            ApplyTransparentPanelBackgrounds(_panel);
            // Compact black brand bar; the feed owns the rest of the panel.
            var padding = RiftPulseChatPanelPreferences.Padding;
            var headerY = RiftPulseChatPanelPreferences.Height * 0.5f - 3.5f;
            _headerBackground = CreateLockPart(root, "RiftPulse Chat Header Background",
                new Vector2(RiftPulseChatPanelPreferences.Width, 7f), new Vector2(0f, headerY));
            if (_headerBackground != null) _headerBackground.color = new Color(0f, 0f, 0f, 0.75f);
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

        private static Sprite GetWhiteSprite()
        {
            if (_whiteSprite == null)
                _whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            return _whiteSprite;
        }

        private static void ApplyTransparentPanelBackgrounds(FloatingScreen panel)
        {
            if (panel == null) return;
            var images = panel.GetComponentsInChildren<Image>(true);
            foreach (var image in images)
            {
                if (image == null) continue;
                var imageName = image.gameObject.name;
                // Only tint the FloatingScreen surface and named background
                // graphics. Keep action buttons, platform marks and lock artwork solid.
                var isPanelSurface = image.transform == panel.transform;
                var isBackground = imageName.IndexOf("background", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    imageName.IndexOf("surface", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    imageName.IndexOf("viewport", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isPanelSurface && !isBackground) continue;
                var tint = image.color;
                tint.a = 0.75f;
                image.color = tint;
            }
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
            image.sprite = GetWhiteSprite();
            image.type = Image.Type.Simple;
            image.color = new Color(0.91f, 0.95f, 1f, 1f);
            image.raycastTarget = false;
            return image;
        }

        private void ApplyGrabHandleStyle()
        {
            if (_panel == null) return;
            _panel.ShowHandle = true;
            _panel.HighlightHandle = true;

            GameObject? handle = null;
            for (var type = _panel.GetType(); type != null && handle == null; type = type.BaseType)
            {
                var field = type.GetField(
                    "handle",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                handle = field?.GetValue(_panel) as GameObject;
            }
            if (handle == null) return;

            // Keep BSML's native controller drag component and its visible white bar.
            // Hide no native renderers: the collider alone is not a visible grab handle.
            handle.SetActive(true);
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
                    RiftPulseChatPanelPreferences.SyncPositionFromWorld(position, camera.transform);
                // Migrate the saved world position into the editable headset-relative X/Y/Z values.
            }
            catch { }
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

        private void SavePlacement()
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
            if (now < _nextPosePersistAt) return;
            var camera = Camera.main;
            if (camera == null) return;

            // Persist the user's controller-dragged pose relative to the headset at
            // the time of the move. Do not run this against a stationary screen when
            // the player simply turns or walks around.
            RiftPulseChatPanelPreferences.SyncPositionFromWorld(position, camera.transform);
            RiftPulseChatPanelPreferences.SaveRotationOffset(
                rotation, RiftPulseChatPanelPreferences.HorizontalCameraRotation(camera.transform));
            _lastPersistedPanelPosition = position;
            _lastPersistedPanelRotation = rotation;
            _nextPosePersistAt = now + 0.25f;
        }

        private void DestroyPanel(bool savePlacement)
        {
            if (_panel == null) return;
            if (savePlacement) SavePlacement();
            Destroy(_panel.gameObject);
            _panel = null;
            _headerBackground = null;
            _headerText = null;
            _text = null;
            _handleLabel = null;
        }

        private async Task RefreshFeed()
        {
            _requestInFlight = true;
            try
            {
                string body;
                int statusCode;
                // The first successful response supplies a server-clock session cutoff.
                // A local PC clock can be skewed and must never decide which messages exist.
                var sessionFeedUrl = string.IsNullOrEmpty(_sessionStartedAtUtc)
                    ? FeedUrl
                    : FeedUrl + "?sessionStartedAt=" + Uri.EscapeDataString(_sessionStartedAtUtc);
                using (var request = new HttpRequestMessage(HttpMethod.Get, sessionFeedUrl))
                {
                    request.Headers.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue(
                            "Bearer", RiftPulsePairingViewController.DeviceCredential);
                    using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                    {
                        statusCode = (int)response.StatusCode;
                        body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }

                if (statusCode >= 200 && statusCode < 300)
                {
                    var serverSessionStart = ReadString(body, "sessionStartedAt");
                    if (!string.IsNullOrEmpty(serverSessionStart)) _sessionStartedAtUtc = serverSessionStart;
                    _pendingUiActions.Enqueue(() => RenderFeed(body));
                }
                else if (statusCode == 401)
                {
                    _pendingUiActions.Enqueue(() =>
                    {
                        if (_panel != null) _panel.gameObject.SetActive(_chatEnabled);
                        if (_headerText != null) _headerText.text = "RiftPulse";
                        if (_text != null)
                        {
                            _text.gameObject.SetActive(true);
                            _text.enabled = true;
                            _text.text = "Open RiftPulse from the Mods panel, generate a pairing code, and enter it on app.riftpulse.me.";
                        }
                    });
                }
                else
                {
                    _pendingUiActions.Enqueue(() => SetFeedStatus("Chat connection paused (HTTP " + statusCode + "). Retrying..."));
                }
            }
            catch (Exception exception)
            {
                var detail = exception is TaskCanceledException ? "Request timed out." : "Could not reach the chat feed.";
                _pendingUiActions.Enqueue(() => SetFeedStatus(detail + " Retrying..."));
            }
            finally
            {
                _pendingUiActions.Enqueue(() => _requestInFlight = false);
            }
        }

        private void SetFeedStatus(string detail)
        {
            if (_panel != null) _panel.gameObject.SetActive(_chatEnabled);
            if (_headerText != null) _headerText.text = "RiftPulse";
            if (_text == null) return;
            _text.gameObject.SetActive(true);
            _text.enabled = true;
            _text.text = detail;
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

        private static string FormatFeedEntry(string provider, string eventKind, string sender, string message, bool moderator)
        {
            var safeSender = Escape(sender, 28);
            var safeMessage = Escape(message, 4096);
            var moderatorBadge = moderator
                ? "<mark=#D6B45D><color=#111111><b> MOD </b></color></mark> "
                : string.Empty;
            var nameColor = RiftPulseChatPanelPreferences.NameColorMode == 1
                ? ChatterNameColor(sender)
                : "#" + ColorUtility.ToHtmlStringRGB(RiftPulseChatPanelPreferences.GetProviderColor(provider));
            if (string.IsNullOrEmpty(eventKind))
                return moderatorBadge + "<color=" + nameColor + "><b>" + safeSender + ":</b></color> <b>" + safeMessage + "</b>\n";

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
            const string accent = "#788BAA";
            return moderatorBadge + "<mark=" + accent + "><color=#FFFFFF><b> " + label + " </b></color></mark> "
                + "<color=" + nameColor + "><b>" + safeSender + ":</b></color> <color=#F4F6FA><b>" + safeMessage + "</b></color>\n";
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
            iconObject.SetActive(true);
            _messageLogoImages.Add(image);
        }

        private void RenderFeed(string? json)
        {
            json ??= string.Empty;
            _lastFeedJson = json;
            RiftPulseAudioRuntime.ProcessFeed(json);
            var enabledMatch = Regex.Match(json, "\\\"chatEnabled\\\"\\s*:\\s*(true|false)");
            _chatEnabled = !enabledMatch.Success || enabledMatch.Groups[1].Value == "true";
            if (_panel != null) _panel.gameObject.SetActive(_chatEnabled);
            if (_text == null) return;
            _text.gameObject.SetActive(true);
            _text.enabled = true;
            ClearMessageLogoImages();
            if (!_chatEnabled) return;

            var total = "-";
            var viewerMatch = Regex.Match(json, "\\\"total\\\"\\s*:\\s*(null|[0-9]+)");
            if (viewerMatch.Success && viewerMatch.Groups[1].Value != "null")
                total = viewerMatch.Groups[1].Value;
            if (_headerText != null) _headerText.text = "RiftPulse";

            var output = new StringBuilder();
            var messageIconRows = new List<Tuple<string, int, int>>();

            var messagesStart = json.IndexOf("\"messages\"", StringComparison.Ordinal);
            var arrayStart = messagesStart < 0 ? -1 : json.IndexOf('[', messagesStart);
            var arrayEnd = arrayStart < 0 ? -1 : FindMatchingArrayEnd(json, arrayStart);
            if (arrayStart >= 0 && arrayEnd > arrayStart)
            {
                var cursor = arrayStart + 1;
                var chatEntries = new List<Tuple<DateTime, string, string, int>>();
                while (cursor < arrayEnd)
                {
                    while (cursor < arrayEnd && (char.IsWhiteSpace(json[cursor]) || json[cursor] == ','))
                        cursor++;
                    var objectStart = json.IndexOf('{', cursor);
                    if (objectStart < 0 || objectStart >= arrayEnd) break;
                    var objectEnd = FindMatchingObjectEnd(json, objectStart);
                    if (objectEnd < 0 || objectEnd > arrayEnd) break;
                    var item = json.Substring(objectStart, objectEnd - objectStart + 1);
                    cursor = objectEnd + 1;
                    var sender = ReadString(item, "displayName");
                    if (sender.Length == 0) sender = ReadString(item, "senderName");
                    var message = ReadString(item, "text");
                    var timestamp = ReadString(item, "receivedAt");
                    if (timestamp.Length == 0) timestamp = ReadString(item, "sentAt");
                    // Do not gate live chat by the headset/PC clock. The API owns receivedAt;
                    // local clock drift can otherwise discard every legitimate incoming message.
                    if (sender.Length == 0 || message.Length == 0) continue;
                    DateTime messageTime;
                    if (!DateTime.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out messageTime))
                        messageTime = DateTime.UtcNow; // display ordering only; never discard chat due to device clock drift
                    var provider = ReadString(item, "provider");
                    var eventKind = ReadString(item, "eventKind");
                    var isModerator = Regex.IsMatch(item, "\"moderator\"\\s*:\\s*true", RegexOptions.IgnoreCase);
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
                // Show only the ten newest complete chat messages/events; long
                // messages wrap instead of being clipped or cut to fit one row.
                if (chatEntries.Count > 10) chatEntries.RemoveRange(0, chatEntries.Count - 10);
                var innerWidth = Mathf.Max(24f, RiftPulseChatPanelPreferences.Width - RiftPulseChatPanelPreferences.Padding * 2f - 3.4f);
                var charsPerMessageLine = Mathf.Max(24f, innerWidth * 0.62f / Mathf.Max(1f, RiftPulseChatPanelPreferences.TextSize / 3.5f));
                var innerHeight = Mathf.Max(1f, RiftPulseChatPanelPreferences.Height - 16f - RiftPulseChatPanelPreferences.Padding * 2f);
                var availableLines = Mathf.Max(1f, innerHeight / Mathf.Max(1.4f, RiftPulseChatPanelPreferences.TextSize * 1.2f));
                // Keep the newest complete messages based on their own wrapped-line
                // estimates, trimming old messages from the top of the feed.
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
                // Bottom-anchored feed: keep chronological order so newest entries sit at the bottom.
                // Capacity trimming above removes the oldest messages from the top.
                var sourceCharacterOffset = 0;
                foreach (var entry in chatEntries)
                {
                    var start = sourceCharacterOffset;
                    sourceCharacterOffset += entry.Item3.Length;
                    messageIconRows.Add(Tuple.Create(entry.Item2, start, sourceCharacterOffset));
                    output.Append(entry.Item3);
                }
                if (chatEntries.Count == 0)
                {
                    output.AppendLine("Waiting for live messages...");
                }
            }
            else
            {
                output.AppendLine("Chat feed response is missing its messages list.");
            }

            _text.text = output.ToString();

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
