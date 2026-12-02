using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RiftPulse.Pcvr
{
    internal sealed class RiftPulseSongRequestPanel : MonoBehaviour
    {
        private const string ApiBase = "https://app.riftpulse.me/api/v1";
        private const long MaxDownloadBytes = 100L * 1024L * 1024L;
        private const long MaxExpandedBytes = 700L * 1024L * 1024L;
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        private static Sprite? _buttonBackgroundSprite;
        private static RiftPulseSongRequestPanel? _instance;
        private static bool _activeGameplayProfile;
        private static bool _profileInitialized;
        private static bool? _settingsProfileOverride;
        private static string _pendingSongHash = "";
        private static string _pendingSongName = "";
        private static bool _pendingSongAutoOpen;
        private static int _songRefreshAttempts;
        private static float _nextSongAttemptAt;
        private static float _nextSongRefreshAt;
        private static object? _pendingSongSelectionLevel;
        private static object? _pendingSongSelectionFlow;

        private sealed class SongRequest
        {
            public string Id = "";
            public string Key = "";
            public string Song = "";
            public string Requester = "";
            public string Provider = "";
            public string Status = "";
        }

        private FloatingScreen? _panel;
        private TextMeshProUGUI? _header;
        private TextMeshProUGUI? _detail;
        private Image? _detailArtwork;
        private Image? _detailCardBackground;
        private Texture2D? _detailArtworkTexture;
        private Sprite? _detailArtworkSprite;
        private string _lastArtworkKey = "";
        private int _artworkRequestId;
        private TextMeshProUGUI? _status;
        private RectTransform? _queueContent;
        private RectTransform? _queueViewport;
        private ScrollRect? _queueScroll;
        private readonly List<Button> _rowButtons = new List<Button>();
        private readonly List<SongRequest> _requests = new List<SongRequest>();
        private readonly List<SongRequest> _historyRequests = new List<SongRequest>();
        private readonly List<SongRequest> _blocklistRequests = new List<SongRequest>();
        private Button? _yesButton;
        private Button? _noButton;
        private Button? _refreshButton;
        private Button? _queueTabButton;
        private Button? _historyTabButton;
        private Button? _clearQueueButton;
        private Button? _queueToggleButton;
        private Button? _blocklistButton;
        private Button? _backButton;
        private Button? _blockSelectedButton;
        private Button? _previousPageButton;
        private Button? _nextPageButton;
        private int _selectedIndex = -1;
        private int _currentPage;
        private bool _showingHistory;
        private bool _showingBlocklist;
        private bool _queueOpen = true;
        private bool _clearConfirmation;
        private bool _blockConfirmation;
        private float _nextPollAt;
        private bool _polling;
        private bool _moduleEnabled = true;
        private bool _actionInProgress;
        private Vector3 _panelOffset = new Vector3(2.1f, 1.55f, 2.4f);
        private Quaternion _panelRotationOffset = Quaternion.identity;
        private Vector3 _panelEulerRotation = new Vector3(0f, 180f, 0f);
        private float _panelWidth = 142f;
        private float _panelHeight = 88f;
        private Vector3 _lastPersistedPosition;
        private Quaternion _lastPersistedRotation = Quaternion.identity;
        private float _nextPoseSaveAt;

        private static string PanelPosePath
        {
            get
            {
                return RiftPulsePcvrPaths.GetPath(
                    _activeGameplayProfile ? "pcvr-bsr-panel-game.pose" : "pcvr-bsr-panel-menu.pose",
                    "pcvr-bsr-panel-pose-v3.txt");
            }
        }

        public static void Initialize()
        {
            if (_instance != null) return;
            _activeGameplayProfile = RiftPulseChatPanelPreferences.CurrentIsGameplayScene;
            _profileInitialized = true;
            var host = new GameObject("RiftPulse BSR Queue Driver");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<RiftPulseSongRequestPanel>();
            _instance.LoadPanelPose();
        }

        public static bool EditingGameplayProfile => _activeGameplayProfile;

        public static void BeginPlacementProfileEdit()
        {
            Initialize();
            _settingsProfileOverride = _activeGameplayProfile;
        }

        private static void SwitchPlacementProfile(bool gameplay)
        {
            var panel = _instance;
            if (panel != null)
            {
                panel.PersistDraggedPose();
                panel.SavePanelPose();
            }
            _activeGameplayProfile = gameplay;
            _profileInitialized = true;
            if (panel == null) return;
            panel._panelOffset = new Vector3(2.1f, 1.55f, 2.4f);
            panel._panelEulerRotation = new Vector3(0f, 180f, 0f);
            panel._panelRotationOffset = Quaternion.identity;
            panel._panelWidth = 142f;
            panel._panelHeight = 88f;
            panel.LoadPanelPose();
            panel.SavePanelPose();
            panel.DestroyPanel();
            if (panel._moduleEnabled)
            {
                panel.EnsurePanel();
                panel.RenderQueue();
            }
        }

        public static void SelectPlacementProfile(bool gameplay)
        {
            BeginPlacementProfileEdit();
            _settingsProfileOverride = gameplay;
            if (gameplay != _activeGameplayProfile)
                SwitchPlacementProfile(gameplay);
        }

        public static void EndPlacementProfileEdit()
        {
            _settingsProfileOverride = null;
        }

        public static float PanelX { get { Initialize(); return _instance != null ? _instance._panelOffset.x : 0f; } set { UpdatePanelPreference(panel => panel._panelOffset.x = Mathf.Clamp(value, -5f, 5f)); } }
        public static float PanelY { get { Initialize(); return _instance != null ? _instance._panelOffset.y : 1.1f; } set { UpdatePanelPreference(panel => panel._panelOffset.y = Mathf.Clamp(value, -4f, 4f)); } }
        public static float PanelZ { get { Initialize(); return _instance != null ? _instance._panelOffset.z : 2.25f; } set { UpdatePanelPreference(panel => panel._panelOffset.z = Mathf.Clamp(value, 0.3f, 8f)); } }
        public static float PanelWidth { get { Initialize(); return _instance != null ? _instance._panelWidth : 142f; } set { UpdatePanelPreference(panel => panel._panelWidth = Mathf.Clamp(value, 60f, 240f)); } }
        public static float PanelHeight { get { Initialize(); return _instance != null ? _instance._panelHeight : 88f; } set { UpdatePanelPreference(panel => panel._panelHeight = Mathf.Clamp(value, 40f, 180f)); } }
        public static float PanelRotationX { get { Initialize(); return _instance != null ? _instance._panelEulerRotation.x : 0f; } set { UpdatePanelPreference(panel => panel._panelEulerRotation.x = Mathf.Clamp(value, -180f, 180f)); } }
        public static float PanelRotationY { get { Initialize(); return _instance != null ? _instance._panelEulerRotation.y : 180f; } set { UpdatePanelPreference(panel => panel._panelEulerRotation.y = Mathf.Clamp(value, 0f, 360f)); } }
        public static float PanelRotationZ { get { Initialize(); return _instance != null ? _instance._panelEulerRotation.z : 0f; } set { UpdatePanelPreference(panel => panel._panelEulerRotation.z = Mathf.Clamp(value, -180f, 180f)); } }

        private static void UpdatePanelPreference(Action<RiftPulseSongRequestPanel> update)
        {
            Initialize();
            var panel = _instance;
            if (panel == null) return;
            if (panel._panel != null) panel.PersistDraggedPose();
            update(panel);
            panel.SavePanelPose();
            if (panel._panel == null) return;
            var camera = Camera.main;
            if (camera != null)
            {
                var cameraTransform = camera.transform;
                var position = RiftPulseChatPanelPreferences.AnchorPosition(cameraTransform)
                    + RiftPulseChatPanelPreferences.HorizontalRight(cameraTransform) * panel._panelOffset.x
                    + Vector3.up * panel._panelOffset.y
                    + RiftPulseChatPanelPreferences.HorizontalForward(cameraTransform) * panel._panelOffset.z;
                panel._panel.ScreenPosition = position;
                panel._panel.ScreenRotation =
                    RiftPulseChatPanelPreferences.HorizontalCameraRotation(cameraTransform) *
                    Quaternion.Euler(panel._panelEulerRotation) * panel._panelRotationOffset;
            }
            panel.RelayoutPanel();
            panel.RenderQueue();
        }

        public static void Shutdown()
        {
            if (_instance == null) return;
            _instance.DestroyPanel();
            Destroy(_instance.gameObject);
            _instance = null;
        }

        public static void Show()
        {
            Initialize();
            if (_instance == null) return;
            _instance.EnsurePanel();
            if (_instance._panel != null) _instance._panel.gameObject.SetActive(_instance._moduleEnabled);
            _instance._showingHistory = false;
            _instance._showingBlocklist = false;
            _instance._clearConfirmation = false;
            _instance._currentPage = 0;
            _instance._selectedIndex = -1;
            _instance.RenderQueue();
            _instance._nextPollAt = 0f;
            _ = _instance.RefreshQueue();
        }

        public static void Recenter()
        {
            Initialize();
            if (_instance == null) return;
            _instance._panelOffset = new Vector3(2.1f, 1.55f, 2.4f);
            _instance._panelEulerRotation = new Vector3(0f, 180f, 0f);
            _instance._panelRotationOffset = Quaternion.identity;
            _instance.SavePanelPose();
            _instance.DestroyPanel();
            Show();
        }

        private void Update()
        {
            var gameplayProfile = _settingsProfileOverride ?? RiftPulseChatPanelPreferences.CurrentIsGameplayScene;
            if (!_profileInitialized)
            {
                _activeGameplayProfile = gameplayProfile;
                _profileInitialized = true;
            }
            else if (gameplayProfile != _activeGameplayProfile)
            {
                PersistDraggedPose();
                SavePanelPose();
                _activeGameplayProfile = gameplayProfile;
                _panelOffset = new Vector3(2.1f, 1.55f, 2.4f);
                _panelEulerRotation = new Vector3(0f, 180f, 0f);
                _panelRotationOffset = Quaternion.identity;
                _panelWidth = 142f;
                _panelHeight = 88f;
                LoadPanelPose();
                DestroyPanel();
                _nextPollAt = 0f;
            }
            // Recreate the floating screen if Beat Saber replaces its scene canvas.
            if (_panel == null)
            {
                if (!EnsurePanel()) return;
                _nextPollAt = 0f;
                RenderQueue();
            }
            var activePanel = _panel;
            if (activePanel == null) return;
            if (activePanel.gameObject.activeSelf != _moduleEnabled)
                activePanel.gameObject.SetActive(_moduleEnabled);
            PersistDraggedPose();
            if (Time.realtimeSinceStartup >= _nextPollAt && !_polling && !_actionInProgress)
            {
                _nextPollAt = Time.realtimeSinceStartup + 1.25f;
                _ = RefreshQueue();
            }
        }

        private void LoadPanelPose()
        {
            try
            {
                if (!File.Exists(PanelPosePath)) return;
                var values = File.ReadAllText(PanelPosePath).Split(new[] { " ", "\r", "\n", "\t" }, StringSplitOptions.RemoveEmptyEntries);
                if (values.Length < 7) return;
                var parsed = new float[7];
                for (var i = 0; i < parsed.Length; i++)
                    if (!float.TryParse(values[i], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed[i])) return;
                _panelOffset = new Vector3(
                    Mathf.Clamp(parsed[0], -5f, 5f),
                    Mathf.Clamp(parsed[1], -4f, 4f),
                    Mathf.Clamp(parsed[2], 0.3f, 8f));
                _panelRotationOffset = new Quaternion(parsed[3], parsed[4], parsed[5], parsed[6]);
                var hasEulerFrame = values.Length >= 13 && values[9] == "3";
                if (hasEulerFrame)
                {
                    if (float.TryParse(values[10], NumberStyles.Float, CultureInfo.InvariantCulture, out var rx)) _panelEulerRotation.x = Mathf.Clamp(rx, -180f, 180f);
                    if (float.TryParse(values[11], NumberStyles.Float, CultureInfo.InvariantCulture, out var ry)) _panelEulerRotation.y = Mathf.Clamp(ry, 0f, 360f);
                    if (float.TryParse(values[12], NumberStyles.Float, CultureInfo.InvariantCulture, out var rz)) _panelEulerRotation.z = Mathf.Clamp(rz, -180f, 180f);
                }
                else
                {
                    // Legacy files stored a camera-relative quaternion.
                    if (Quaternion.Angle(_panelRotationOffset, Quaternion.identity) < 0.01f)
                        _panelRotationOffset = Quaternion.identity;
                    else
                        _panelRotationOffset = Quaternion.Inverse(Quaternion.Euler(_panelEulerRotation)) * _panelRotationOffset;
                }
                if (values.Length >= 9)
                {
                    if (float.TryParse(values[7], NumberStyles.Float, CultureInfo.InvariantCulture, out var width))
                        _panelWidth = Mathf.Clamp(width, 60f, 240f);
                    if (float.TryParse(values[8], NumberStyles.Float, CultureInfo.InvariantCulture, out var height))
                        _panelHeight = Mathf.Clamp(height, 40f, 180f);
                }

                // Migrate only the old untouched default; custom dragged poses remain unchanged.
                var legacyDefault = Mathf.Abs(_panelOffset.x) < 0.0001f &&
                    Mathf.Abs(_panelOffset.y - 1.1f) < 0.0001f &&
                    Mathf.Abs(_panelOffset.z - 2.25f) < 0.0001f;
                var defaultRotation = Mathf.Abs(_panelEulerRotation.x) < 0.001f &&
                    Mathf.Abs(_panelEulerRotation.y - 180f) < 0.001f &&
                    Mathf.Abs(_panelEulerRotation.z) < 0.001f &&
                    Quaternion.Angle(_panelRotationOffset, Quaternion.identity) < 0.01f;
                if (legacyDefault && defaultRotation)
                {
                    _panelOffset = new Vector3(2.1f, 1.55f, 2.4f);
                    SavePanelPose();
                }
            }
            catch
            {
                _panelOffset = new Vector3(2.1f, 1.55f, 2.4f);
                _panelEulerRotation = new Vector3(0f, 180f, 0f);
                _panelRotationOffset = Quaternion.identity;
            }
        }
        private void SavePanelPose()
        {
            try
            {
                File.WriteAllText(PanelPosePath, string.Join(" ", new[] {
                    _panelOffset.x.ToString("R", CultureInfo.InvariantCulture),
                    _panelOffset.y.ToString("R", CultureInfo.InvariantCulture),
                    _panelOffset.z.ToString("R", CultureInfo.InvariantCulture),
                    _panelRotationOffset.x.ToString("R", CultureInfo.InvariantCulture),
                    _panelRotationOffset.y.ToString("R", CultureInfo.InvariantCulture),
                    _panelRotationOffset.z.ToString("R", CultureInfo.InvariantCulture),
                    _panelRotationOffset.w.ToString("R", CultureInfo.InvariantCulture),
                    _panelWidth.ToString("R", CultureInfo.InvariantCulture),
                    _panelHeight.ToString("R", CultureInfo.InvariantCulture),
                    "3",
                    _panelEulerRotation.x.ToString("R", CultureInfo.InvariantCulture),
                    _panelEulerRotation.y.ToString("R", CultureInfo.InvariantCulture),
                    _panelEulerRotation.z.ToString("R", CultureInfo.InvariantCulture)
                }));
            }
            catch { }
        }

        private void PersistDraggedPose()
        {
            if (_panel == null) return;
            var position = _panel.ScreenPosition;
            var rotation = _panel.ScreenRotation;
            if (Vector3.Distance(position, _lastPersistedPosition) < 0.005f &&
                Quaternion.Angle(rotation, _lastPersistedRotation) < 0.5f) return;
            if (Time.realtimeSinceStartup < _nextPoseSaveAt) return;
            var camera = Camera.main;
            if (camera == null) return;
            var transform = camera.transform;
            var delta = position - RiftPulseChatPanelPreferences.AnchorPosition(transform);
            _panelOffset.x = Mathf.Clamp(Vector3.Dot(delta, RiftPulseChatPanelPreferences.HorizontalRight(transform)), -5f, 5f);
            _panelOffset.y = Mathf.Clamp(delta.y, -4f, 4f);
            _panelOffset.z = Mathf.Clamp(Vector3.Dot(delta, RiftPulseChatPanelPreferences.HorizontalForward(transform)), 0.3f, 8f);
            var baseRotation = RiftPulseChatPanelPreferences.HorizontalCameraRotation(transform) * Quaternion.Euler(_panelEulerRotation);
            _panelRotationOffset = Quaternion.Inverse(baseRotation) * rotation;
            SavePanelPose();
            _lastPersistedPosition = position;
            _lastPersistedRotation = rotation;
            _nextPoseSaveAt = Time.realtimeSinceStartup + 0.25f;
        }

        private bool EnsurePanel()
        {
            if (_panel != null) return true;
            var camera = Camera.main;
            if (camera == null) return false;
            LoadPanelPose();
            var transform = camera.transform;
            var forward = RiftPulseChatPanelPreferences.HorizontalForward(transform);
            var right = RiftPulseChatPanelPreferences.HorizontalRight(transform);
            var position = RiftPulseChatPanelPreferences.AnchorPosition(transform) + right * _panelOffset.x + Vector3.up * _panelOffset.y + forward * _panelOffset.z;
            var cameraRotation = RiftPulseChatPanelPreferences.HorizontalCameraRotation(transform);
            // The standard 180-degree local yaw presents the canvas face toward the player.
            var rotation = cameraRotation * Quaternion.Euler(_panelEulerRotation) * _panelRotationOffset;
            _panel = FloatingScreen.CreateFloatingScreen(new Vector2(_panelWidth, _panelHeight), true, position, rotation, 0f, true);
            if (_panel == null) return false;
            _panel.ShowHandle = true;
            _panel.HighlightHandle = true;
            // Detach from scene-owned menu canvases before making the queue persistent.
            if (_panel.transform.parent != null)
                _panel.transform.SetParent(null, true);
            DontDestroyOnLoad(_panel.gameObject);
            var root = _panel.GetComponent<RectTransform>();
            // Cover the FloatingScreen prefab surface with an explicit dark layer.
            // Its inherited HMUI/world-space surface can remain white even when its
            // root Image color is changed, so every BSR control renders over this layer.
            var panelSurfaceObject = new GameObject("RiftPulse BSR Panel Surface", typeof(RectTransform), typeof(Image));
            var panelSurfaceRect = panelSurfaceObject.GetComponent<RectTransform>();
            panelSurfaceRect.SetParent(root, false);
            panelSurfaceRect.anchorMin = Vector2.zero;
            panelSurfaceRect.anchorMax = Vector2.one;
            panelSurfaceRect.offsetMin = Vector2.zero;
            panelSurfaceRect.offsetMax = Vector2.zero;
            panelSurfaceRect.SetAsFirstSibling();
            var panelSurfaceImage = panelSurfaceObject.GetComponent<Image>();
            panelSurfaceImage.sprite = GetButtonBackgroundSprite();
            panelSurfaceImage.type = Image.Type.Simple;
            panelSurfaceImage.color = new Color(0.008f, 0.012f, 0.028f, 0.98f);
            panelSurfaceImage.material = null;
            panelSurfaceImage.raycastTarget = false;
            panelSurfaceImage.SetAllDirty();
            var background = root.gameObject.GetComponent<Image>();
            if (background != null) background.color = new Color(0.018f, 0.028f, 0.060f, 0.75f);

            _header = CreateText(root, "RiftPulse", new Vector2(-_panelWidth * 0.07f, _panelHeight * 0.5f - 5f), new Vector2(_panelWidth * 0.70f, 7f), 4.2f, TextAlignmentOptions.Center);
            _backButton = CreateButton(root, "BSR Back To Queue", "BACK", new Vector2(_panelWidth * 0.42f, _panelHeight * 0.5f - 5f), new Vector2(_panelWidth * 0.13f, _panelHeight * 0.065f), ShowQueueTab);
            SetButtonTint(_backButton, new Color(0.08f, 0.28f, 0.48f, 1f));
            _status = CreateText(root, "Connecting to the live queue...", new Vector2(0f, -_panelHeight * 0.5f + 4f), new Vector2(_panelWidth - 14f, 4f), 2.0f, TextAlignmentOptions.Center);
            var detailCardObject = new GameObject("RiftPulse BSR Detail Card", typeof(RectTransform), typeof(Image));
            var detailCardRect = detailCardObject.GetComponent<RectTransform>();
            detailCardRect.SetParent(root, false);
            detailCardRect.anchorMin = detailCardRect.anchorMax = new Vector2(0.5f, 0.5f);
            detailCardRect.pivot = new Vector2(0.5f, 0.5f);
            detailCardRect.anchoredPosition = new Vector2(_panelWidth * 0.246f, _panelHeight * 0.16f);
            detailCardRect.sizeDelta = new Vector2(_panelWidth * 0.44f, _panelHeight * 0.44f);
            _detailCardBackground = detailCardObject.GetComponent<Image>();
            _detailCardBackground.sprite = GetButtonBackgroundSprite();
            _detailCardBackground.color = new Color(0.018f, 0.032f, 0.058f, 0.92f);
            _detailCardBackground.raycastTarget = false;
            // The right-hand half is the selected-song detail pane. Cover art
            // sits above the metadata; approval/removal controls remain below it.
            var artworkObject = new GameObject("RiftPulse BSR Song Cover", typeof(RectTransform), typeof(Image));
            var artworkRect = artworkObject.GetComponent<RectTransform>();
            artworkRect.SetParent(root, false);
            artworkRect.anchorMin = new Vector2(0.5f, 0.5f);
            artworkRect.anchorMax = new Vector2(0.5f, 0.5f);
            artworkRect.pivot = new Vector2(0.5f, 0.5f);
            artworkRect.anchoredPosition = new Vector2(_panelWidth * 0.255f, _panelHeight * 0.245f);
            artworkRect.sizeDelta = new Vector2(13f, 13f);
            _lastArtworkKey = "";
            _detailArtwork = artworkObject.GetComponent<Image>();
            _detailArtwork.color = new Color(0.10f, 0.18f, 0.30f, 1f);
            _detailArtwork.sprite = GetButtonBackgroundSprite();
            _detailArtwork.preserveAspect = true;
            _detailArtwork.raycastTarget = false;
            _detailArtwork.enabled = false;
            _detail = CreateText(root, "♫  SELECT A REQUEST\n\nChoose a song to review it.", new Vector2(_panelWidth * 0.255f, -_panelHeight * 0.005f), new Vector2(_panelWidth * 0.405f, _panelHeight * 0.24f), 1.9f, TextAlignmentOptions.TopLeft);

            _queueTabButton = null;
            _clearQueueButton = CreateButton(root, "BSR Clear Queue", "CLEAR QUEUE", new Vector2(-_panelWidth * 0.36f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), RequestClearQueueConfirmation);
            _historyTabButton = CreateButton(root, "BSR Recent Songs", "RECENT SONGS", new Vector2(-_panelWidth * 0.12f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), ShowHistoryTab);
            _queueToggleButton = CreateButton(root, "BSR Queue Toggle", "CLOSE QUEUE", new Vector2(_panelWidth * 0.12f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), () => { _ = ToggleQueueOpen(); });
            _blocklistButton = CreateButton(root, "BSR Blocklist", "BLOCKLIST", new Vector2(_panelWidth * 0.36f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), ShowBlocklistTab);
            _previousPageButton = CreateButton(root, "BSR Previous Page", "‹  PREVIOUS", new Vector2(-_panelWidth * 0.36f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.20f, _panelHeight * 0.075f), () => ChangePage(-1));
            _nextPageButton = CreateButton(root, "BSR Next Page", "NEXT  ›", new Vector2(-_panelWidth * 0.145f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.20f, _panelHeight * 0.075f), () => ChangePage(1));
            CreateQueueScrollView(root);
            _yesButton = CreateButton(root, "BSR Approve", "YES  /  DOWNLOAD", new Vector2(_panelWidth * 0.246f, -_panelHeight * 0.125f), new Vector2(_panelWidth * 0.338f, _panelHeight * 0.075f), () => { _ = ApproveSelected(); });
            _noButton = CreateButton(root, "BSR Reject", "NO  /  REMOVE", new Vector2(_panelWidth * 0.246f, -_panelHeight * 0.225f), new Vector2(_panelWidth * 0.338f, _panelHeight * 0.075f), () => { _ = RejectSelected(); });
            _blockSelectedButton = CreateButton(root, "BSR Block Selected", "BLOCK", new Vector2(_panelWidth * 0.246f, -_panelHeight * 0.325f), new Vector2(_panelWidth * 0.338f, _panelHeight * 0.075f), RequestBlockConfirmation);
            _refreshButton = CreateButton(root, "BSR Refresh", "REFRESH QUEUE", new Vector2(-_panelWidth * 0.255f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.18f, _panelHeight * 0.075f), () => { _ = RefreshQueue(); });
            SetButtonTint(_yesButton, new Color(0.055f, 0.25f, 0.19f, 1f));
            SetButtonTint(_noButton, new Color(0.28f, 0.075f, 0.12f, 1f));
            SetButtonTint(_blockSelectedButton, new Color(0.55f, 0.10f, 0.14f, 1f));
            SetButtonTint(_refreshButton, new Color(0.075f, 0.16f, 0.29f, 1f));
            SetButtonTint(_clearQueueButton, new Color(0.42f, 0.08f, 0.10f, 1f));
            SetButtonTint(_historyTabButton, new Color(0.30f, 0.15f, 0.08f, 1f));
            SetButtonTint(_queueToggleButton, new Color(0.30f, 0.30f, 0.34f, 1f));
            SetButtonTint(_blocklistButton, new Color(0.30f, 0.08f, 0.12f, 1f));
            SetButtonTint(_previousPageButton, new Color(0.035f, 0.075f, 0.14f, 1f));
            SetButtonTint(_nextPageButton, new Color(0.035f, 0.075f, 0.14f, 1f));
            var hint = CreateText(root, "DRAG TO MOVE", new Vector2(0f, -_panelHeight * 0.5f + 2.2f), new Vector2(70f, 3.5f), 1.65f, TextAlignmentOptions.Center);
            hint.color = new Color(0.34f, 0.88f, 1f, 1f);
            ApplyGrabHandleStyle();
            _lastPersistedPosition = _panel.ScreenPosition;
            _lastPersistedRotation = _panel.ScreenRotation;
            ApplyPanelBackgroundOpacity();
            RenderQueue();
            return true;
        }

        private void ApplyPanelBackgroundOpacity()
        {
            if (_panel == null) return;
            // Use the exact same background targeting and alpha as the working
            // Chat FloatingScreen so BSR cannot retain an opaque prefab layer.
            foreach (var image in _panel.GetComponentsInChildren<Image>(true))
            {
                if (image == null) continue;
                if (image.gameObject.name == "RiftPulse BSR Panel Surface" || image.gameObject.name == "RiftPulse BSR Detail Card") continue;
                // Preserve our button backgrounds; darken only inherited surfaces.
                if (image.gameObject.name.StartsWith("BSR ", StringComparison.Ordinal) &&
                    image.gameObject.name.EndsWith(" Background", StringComparison.Ordinal))
                    continue;
                image.color = new Color(0.018f, 0.028f, 0.060f, 0.75f);
            }
        }

        private void CreateQueueScrollView(RectTransform root)
        {
            var viewportObject = new GameObject(
                "RiftPulse BSR Queue Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            var viewportRect = viewportObject.GetComponent<RectTransform>();
            viewportRect.SetParent(root, false);
            viewportRect.anchorMin = viewportRect.anchorMax = new Vector2(0.5f, 0.5f);
            viewportRect.pivot = new Vector2(0.5f, 0.5f);
            viewportRect.anchoredPosition = new Vector2(-_panelWidth * 0.255f, -_panelHeight * 0.005f);
            viewportRect.sizeDelta = new Vector2(_panelWidth * 0.44f, _panelHeight * 0.55f);
            var viewportImage = viewportObject.GetComponent<Image>();
            viewportImage.color = new Color(0.025f, 0.04f, 0.075f, 0.75f);
            viewportImage.raycastTarget = true;
            viewportObject.GetComponent<Mask>().showMaskGraphic = false;

            var contentObject = new GameObject(
                "RiftPulse BSR Queue Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var contentRect = contentObject.GetComponent<RectTransform>();
            contentRect.SetParent(viewportRect, false);
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, 0f);
            var layout = contentObject.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 0.8f;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(1, 1, 1, 1);
            var fitter = contentObject.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _queueViewport = viewportRect;
            _queueScroll = viewportObject.GetComponent<ScrollRect>();
            _queueScroll.viewport = viewportRect;
            _queueScroll.content = contentRect;
            _queueScroll.horizontal = false;
            // PCVR uses fixed-size pages (four rows maximum) rather than a
            // long scrolling list, matching the Quest queue navigation.
            _queueScroll.vertical = true;
            _queueScroll.movementType = ScrollRect.MovementType.Clamped;
            _queueScroll.scrollSensitivity = 12f;
            _queueContent = contentRect;
        }

        private TextMeshProUGUI CreateText(Transform parent, string value, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions alignment)
        {
            var go = new GameObject("RiftPulse BSR Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = go.GetComponent<TextMeshProUGUI>();
            var font = RiftPulseChatPanel.ResolvePanelFont();
            if (font != null) text.font = font;
            text.text = value;
            text.fontStyle = FontStyles.Bold;
            text.fontSize = fontSize * TextScale;
            text.color = new Color(0.92f, 0.95f, 1f, 1f);
            text.enableWordWrapping = true;
            text.alignment = alignment;
            text.richText = true;
            return text;
        }

        private float TextScale => Mathf.Clamp(1f / Mathf.Min(_panelWidth / 142f, _panelHeight / 88f), 1f, 1.5f);

        private void ApplyGrabHandleStyle()
        {
            if (_panel == null) return;
            _panel.ShowHandle = true;
            _panel.HighlightHandle = true;
            GameObject? handle = null;
            for (var type = _panel.GetType(); type != null && handle == null; type = type.BaseType)
            {
                var field = type.GetField("handle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                handle = field?.GetValue(_panel) as GameObject;
            }
            if (handle == null) return;
            handle.SetActive(true);
            handle.transform.localPosition = new Vector3(0f, -_panelHeight * 0.5f + 2.2f, 0f);
            handle.transform.localRotation = Quaternion.identity;
            handle.transform.localScale = Vector3.one;
            // Match the working chat panel: keep the native visible grab handle
            // and its controller hitbox. Disabling this renderer made BSR immovable
            // by sight even though its collider was still present.
            var renderer = handle.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.enabled = true;
                renderer.material.color = Color.white;
            }
            var collider = handle.GetComponent<BoxCollider>();
            if (collider == null) collider = handle.AddComponent<BoxCollider>();
            collider.center = Vector3.zero;
            collider.size = new Vector3(Mathf.Clamp(_panelWidth * 0.34f, 24f, 42f), 4.5f, 4.5f);
        }

        private void RelayoutPanel()
        {
            if (_panel == null) return;
            _panel.ScreenSize = new Vector2(_panelWidth, _panelHeight);
            var panelBackground = _panel.GetComponent<Image>();
            if (panelBackground != null)
                panelBackground.color = new Color(0.018f, 0.028f, 0.060f, 1f);
            ApplyPanelBackgroundOpacity();
            if (_header != null)
            {
                var rect = _header.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(-_panelWidth * 0.07f, _panelHeight * 0.5f - 5f);
                rect.sizeDelta = new Vector2(_panelWidth * 0.70f, 7f);
                _header.fontSize = 4.2f * TextScale;
            }
            SetButtonLayout(_backButton, new Vector2(_panelWidth * 0.42f, _panelHeight * 0.5f - 5f), new Vector2(_panelWidth * 0.13f, _panelHeight * 0.065f));
            if (_status != null)
            {
                var rect = _status.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(0f, -_panelHeight * 0.5f + 4f);
                rect.sizeDelta = new Vector2(_panelWidth - 14f, 4f);
                _status.fontSize = 2.0f * TextScale;
            }
            if (_detailCardBackground != null)
            {
                var cardRect = _detailCardBackground.GetComponent<RectTransform>();
                cardRect.anchoredPosition = new Vector2(_panelWidth * 0.255f, _panelHeight * 0.13f);
                cardRect.sizeDelta = new Vector2(_panelWidth * 0.45f, _panelHeight * 0.46f);
            }
            if (_detailArtwork != null)
            {
                var artworkRect = _detailArtwork.GetComponent<RectTransform>();
                artworkRect.anchoredPosition = new Vector2(_panelWidth * 0.255f, _panelHeight * 0.245f);
                artworkRect.sizeDelta = new Vector2(13f, 13f);
            }
            if (_detail != null)
            {
                var rect = _detail.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(_panelWidth * 0.255f, -_panelHeight * 0.005f);
                rect.sizeDelta = new Vector2(_panelWidth * 0.405f, _panelHeight * 0.24f);
                _detail.fontSize = 1.9f * TextScale;
            }
            if (_queueViewport != null)
            {
                _queueViewport.anchoredPosition = new Vector2(-_panelWidth * 0.255f, -_panelHeight * 0.005f);
                _queueViewport.sizeDelta = new Vector2(_panelWidth * 0.44f, _panelHeight * 0.55f);
            }
            SetButtonLayout(_clearQueueButton, new Vector2(-_panelWidth * 0.36f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f));
            SetButtonLayout(_historyTabButton, new Vector2(-_panelWidth * 0.12f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f));
            SetButtonLayout(_queueToggleButton, new Vector2(_panelWidth * 0.12f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f));
            SetButtonLayout(_blocklistButton, new Vector2(_panelWidth * 0.36f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f));
            SetButtonLayout(_previousPageButton, new Vector2(-_panelWidth * 0.36f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.20f, _panelHeight * 0.075f));
            SetButtonLayout(_nextPageButton, new Vector2(-_panelWidth * 0.145f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.20f, _panelHeight * 0.075f));
            SetButtonLayout(_yesButton, new Vector2(_panelWidth * 0.246f, -_panelHeight * 0.125f), new Vector2(_panelWidth * 0.338f, _panelHeight * 0.075f));
            SetButtonLayout(_noButton, new Vector2(_panelWidth * 0.246f, -_panelHeight * 0.225f), new Vector2(_panelWidth * 0.338f, _panelHeight * 0.075f));
            SetButtonLayout(_blockSelectedButton, new Vector2(_panelWidth * 0.246f, -_panelHeight * 0.325f), new Vector2(_panelWidth * 0.338f, _panelHeight * 0.075f));
            SetButtonLayout(_refreshButton, new Vector2(-_panelWidth * 0.255f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.18f, _panelHeight * 0.075f));            ApplyGrabHandleStyle();
            foreach (var row in _rowButtons)
            {
                if (row == null) continue;
                var rowRect = row.GetComponent<RectTransform>();
                rowRect.sizeDelta = new Vector2(_panelWidth * 0.425f, _panelHeight * 0.095f);
                var label = row.GetComponentInChildren<TextMeshProUGUI>();
                if (label != null) label.fontSize = 2.7f * TextScale;
                var element = row.GetComponent<LayoutElement>();
                if (element != null) { element.preferredWidth = _panelWidth * 0.465f; element.preferredHeight = _panelHeight * 0.102f; }
            }
            if (_queueContent != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_queueContent);
        }

        private void SetButtonLayout(Button? button, Vector2 position, Vector2 size)
        {
            if (button == null) return;
            var rect = button.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
            {
                label.fontSize = 3.0f * TextScale;
                label.GetComponent<RectTransform>().sizeDelta = size - new Vector2(2f, 1f);
            }
        }

        private static Sprite GetButtonBackgroundSprite()
        {
            // Use Unity's built-in white sprite so the standard UI Image shader
            // applies its vertex tint reliably on the Beat Saber 1.40.8 canvas.
            if (_buttonBackgroundSprite != null) return _buttonBackgroundSprite;
            _buttonBackgroundSprite = Sprite.Create(
                Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            _buttonBackgroundSprite.name = "RiftPulse BSR White UI Sprite";
            return _buttonBackgroundSprite;
        }

        private Button CreateButton(Transform parent, string name, string label, Vector2 position, Vector2 size, Action action)
        {
            // Do not use HMUI.ImageView for the BSR controls. Its world-space
            // material keeps drawing a bright prefab surface despite color
            // changes. A plain child Unity Image uses the solid sprite pixels
            // themselves, so the button background cannot glow white.
            var go = new GameObject(name, typeof(RectTransform), typeof(Button));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            var backgroundObject = new GameObject(name + " Background", typeof(RectTransform), typeof(Image));
            var backgroundRect = backgroundObject.GetComponent<RectTransform>();
            backgroundRect.SetParent(rect, false);
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.pivot = new Vector2(0.5f, 0.5f);
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            backgroundRect.localScale = Vector3.one;

            var backgroundImage = backgroundObject.GetComponent<Image>();
            backgroundImage.sprite = GetButtonBackgroundSprite();
            backgroundImage.type = Image.Type.Simple;
            backgroundImage.color = new Color(0.055f, 0.085f, 0.15f, 1f);
            backgroundImage.material = null;
            backgroundImage.raycastTarget = true;
            // Keep the child image independent from any inherited Beat Saber UI material.
            backgroundImage.preserveAspect = false;
            backgroundImage.SetAllDirty();

            var button = go.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = backgroundImage;
            button.onClick.AddListener(new UnityAction(() => action()));

            var labelText = CreateText(rect, label, Vector2.zero,
                size - new Vector2(2f, 1f), 3.0f, TextAlignmentOptions.Center);
            labelText.raycastTarget = false;
            labelText.transform.SetAsLastSibling();
            SetButtonTint(button, new Color(0.055f, 0.085f, 0.15f, 1f));
            return button;
        }

        private static void SetButtonTint(Button? button, Color tint)
        {
            if (button == null) return;
            // targetGraphic is the dedicated child Image created above. This
            // avoids modifying an unrelated text graphic or prefab background.
            var image = button.targetGraphic as Image;
            if (image == null) return;
            image.sprite = GetButtonBackgroundSprite();
            image.type = Image.Type.Simple;
            image.color = tint;
            image.material = null;
            image.SetAllDirty();
        }

        private List<SongRequest> VisibleRequests => _showingBlocklist ? _blocklistRequests
            : _showingHistory ? _historyRequests : _requests;

        private void SelectRequest(int index)
        {
            var visible = VisibleRequests;
            if (index < 0 || index >= visible.Count) return;
            _selectedIndex = index;
            _currentPage = 0;
            RenderQueue();
        }

        private void ShowQueueTab()
        {
            _showingHistory = false;
            _showingBlocklist = false;
            _clearConfirmation = false;
            _blockConfirmation = false;
            _currentPage = 0;
            _selectedIndex = -1;
            RenderQueue();
        }

        private void ShowHistoryTab()
        {
            _showingHistory = true;
            _showingBlocklist = false;
            _clearConfirmation = false;
            _blockConfirmation = false;
            _currentPage = 0;
            _selectedIndex = -1;
            RenderQueue();
        }

        private void ShowBlocklistTab()
        {
            _showingHistory = false;
            _showingBlocklist = true;
            _clearConfirmation = false;
            _blockConfirmation = false;
            _currentPage = 0;
            _selectedIndex = -1;
            RenderQueue();
        }

        private void ChangePage(int delta)
        {
            var visible = VisibleRequests;
            var maxPage = visible.Count == 0 ? 0 : (visible.Count - 1) / 4;
            _currentPage = Mathf.Clamp(_currentPage + delta, 0, maxPage);
            _selectedIndex = visible.Count == 0 ? -1 : _currentPage * 4;
            RenderQueue();
        }

        private async Task LoadSelectedArtwork(SongRequest item)
        {
            if (_detailArtwork == null || string.IsNullOrWhiteSpace(item.Key) ||
                !Regex.IsMatch(item.Key, "^[a-fA-F0-9]{5,8}$") ||
                string.Equals(_lastArtworkKey, item.Key, StringComparison.OrdinalIgnoreCase))
                return;

            _lastArtworkKey = item.Key;
            var requestId = ++_artworkRequestId;
            _detailArtwork.sprite = GetButtonBackgroundSprite();
            _detailArtwork.color = new Color(0.10f, 0.18f, 0.30f, 1f);
            _detailArtwork.enabled = true;
            try
            {
                var metadata = await Http.GetStringAsync(
                    "https://api.beatsaver.com/maps/id/" + Uri.EscapeDataString(item.Key)).ConfigureAwait(false);
                var coverMatch = Regex.Match(metadata,
                    "\"coverURL\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
                var hashMatch = Regex.Match(metadata,
                    "\"hash\"\\s*:\\s*\"([a-fA-F0-9]{40})\"");

                var coverUrl = coverMatch.Success ? coverMatch.Groups[1].Value.Replace("\\/", "/") : "";
                Uri? coverUri = null;
                if (Uri.TryCreate(coverUrl, UriKind.Absolute, out var parsedCover) &&
                    parsedCover.Scheme == Uri.UriSchemeHttps &&
                    (parsedCover.Host.Equals("beatsaver.com", StringComparison.OrdinalIgnoreCase) ||
                     parsedCover.Host.EndsWith(".beatsaver.com", StringComparison.OrdinalIgnoreCase)))
                    coverUri = parsedCover;

                // BeatSaver's canonical CDN cover path is hash-based. Use it when
                // the API omits or changes the coverURL field.
                if (coverUri == null && hashMatch.Success &&
                    Uri.TryCreate("https://cdn.beatsaver.com/" + hashMatch.Groups[1].Value + ".jpg",
                        UriKind.Absolute, out var fallbackCover))
                    coverUri = fallbackCover;
                if (coverUri == null) return;

                var bytes = await Http.GetByteArrayAsync(coverUri).ConfigureAwait(false);
                if (bytes.Length < 128 || bytes.Length > 4 * 1024 * 1024) return;

                MainThread(() =>
                {
                    if (requestId != _artworkRequestId || _detailArtwork == null) return;
                    var visible = VisibleRequests;
                    if (_selectedIndex < 0 || _selectedIndex >= visible.Count ||
                        !string.Equals(visible[_selectedIndex].Key, item.Key, StringComparison.OrdinalIgnoreCase))
                        return;

                    if (_detailArtworkSprite != null) Destroy(_detailArtworkSprite);
                    if (_detailArtworkTexture != null) Destroy(_detailArtworkTexture);
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!texture.LoadImage(bytes))
                    {
                        Destroy(texture);
                        return;
                    }
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Bilinear;
                    _detailArtworkTexture = texture;
                    _detailArtworkSprite = Sprite.Create(texture,
                        new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                    _detailArtwork.sprite = _detailArtworkSprite;
                    _detailArtwork.color = Color.white;
                    _detailArtwork.enabled = true;
                });
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] Could not load BeatSaver cover art for " + item.Key + ": " + exception.Message);
                // Keep the framed placeholder visible rather than opening an empty detail pane.
            }
        }
        private void SetDetailPaneVisible(bool visible)
        {
            if (_detailCardBackground != null) _detailCardBackground.gameObject.SetActive(visible);
            if (_detailArtwork != null) _detailArtwork.gameObject.SetActive(visible);
            if (_detail != null) _detail.gameObject.SetActive(visible);
        }
        private void RenderQueue()
        {
            foreach (var button in _rowButtons)
                if (button != null) Destroy(button.gameObject);
            _rowButtons.Clear();

            var visible = VisibleRequests;
            const int pageSize = 100;
            _currentPage = 0;
            var start = 0;
            var end = Math.Min(visible.Count, pageSize);

            if (_header != null) _header.text = _showingHistory ? "RECENT SONGS" : _showingBlocklist ? "BLOCKLIST" : "RiftPulse";
            SetButtonLabel(_queueToggleButton, _queueOpen ? "CLOSE QUEUE" : "OPEN QUEUE");
            SetButtonTint(_historyTabButton, _showingHistory ? new Color(0.95f, 0.48f, 0.16f, 1f) : new Color(0.30f, 0.15f, 0.08f, 1f));
            SetButtonTint(_blocklistButton, _showingBlocklist ? new Color(0.95f, 0.20f, 0.26f, 1f) : new Color(0.30f, 0.08f, 0.12f, 1f));
            if (_backButton != null)
            {
                _backButton.gameObject.SetActive(_showingHistory || _showingBlocklist);
                _backButton.interactable = !_actionInProgress;
            }
            SetButtonTint(_queueToggleButton, _queueOpen
                ? new Color(0.30f, 0.30f, 0.34f, 1f)
                : new Color(0.10f, 0.38f, 0.22f, 1f));

            if (_clearConfirmation || _blockConfirmation)
            {
                SetDetailPaneVisible(true);
                if (_detail != null) _detail.text = _clearConfirmation
                    ? "ARE YOU SURE YOU WANT TO CLEAR THE ENTIRE QUEUE?\n\nThis removes every active song request from your account."
                    : "ARE YOU SURE YOU WANT TO BLOCK THIS SONG?\n\nIt will be removed from the queue and future requests will be rejected.";
                SetButtonLabel(_yesButton, _clearConfirmation ? "YES, CLEAR" : "YES, BLOCK");
                SetButtonLabel(_noButton, "NO, CANCEL");
                SetActionButtons(!_actionInProgress);
                if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(false); _blockSelectedButton.interactable = false; }
            }
            else if (_selectedIndex < 0 || _selectedIndex >= visible.Count)
            {
                SetDetailPaneVisible(false);
                SetActionButtons(false);
                if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(false); _blockSelectedButton.interactable = false; }
                if (_status != null && !_actionInProgress) _status.text = visible.Count == 0 ? (_showingBlocklist ? "No blocked songs." : _showingHistory ? "No recent songs." : "Waiting for viewer requests") : "Select a song to review it";
            }
            else if (visible.Count == 0)
            {
                if (_detailArtwork != null) _detailArtwork.enabled = false;
                if (_detail != null)
                    _detail.text = _showingBlocklist
                        ? "BLOCKLIST EMPTY\n\nSongs you block from the request queue will appear here."
                        : _showingHistory
                            ? "NO RECENT SONGS YET\n\nYour latest 15 request results will appear here."
                            : "NO REQUESTS YET\n\nViewer requests from Twitch, YouTube, and TikTok will appear here.";
                SetActionButtons(false);
                if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(false); _blockSelectedButton.interactable = false; }
                if (_status != null && !_actionInProgress)
                    _status.text = _showingBlocklist ? "No blocked songs." :
                        _showingHistory ? "No recent songs." : "Queue is clear  •  Waiting for viewer requests";
            }
            else
            {
                SetDetailPaneVisible(true);
                if (_selectedIndex < start || _selectedIndex >= end)
                    _selectedIndex = start;

                for (var i = start; i < end; i++)
                {
                    var item = visible[i];
                    var song = string.IsNullOrWhiteSpace(item.Song) ? "BeatSaver " + item.Key : item.Song;
                    if (song.Length > 34) song = song.Substring(0, 31) + "...";
                    var stateLabel = _showingBlocklist ? "  /  BLOCKED" : _showingHistory
                        ? (item.Status == "downloaded" ? "  /  DOWNLOADED"
                            : item.Status == "played" ? "  /  PLAYED"
                            : item.Status == "rejected" ? "  /  REMOVED" : "  /  " + item.Status.ToUpperInvariant())
                        : (item.Status == "playing" ? "  /  READY" : "");
                    var rowIndex = i;
                    var selected = i == _selectedIndex;
                    var button = CreateButton(_queueContent!, "BSR Song Row " + i,
                        (selected ? "▶  " : "♫  ") + (i + 1) + "  " + song + stateLabel,
                        Vector2.zero, new Vector2(_panelWidth * 0.425f, _panelHeight * 0.095f),
                        () => SelectRequest(rowIndex));
                    var layout = button.GetComponent<LayoutElement>();
                    if (layout == null) layout = button.gameObject.AddComponent<LayoutElement>();
                    layout.preferredWidth = _panelWidth * 0.425f;
                    layout.preferredHeight = _panelHeight * 0.095f;
                    layout.flexibleWidth = 0f;
                    layout.flexibleHeight = 0f;
                    button.interactable = true;
                    var rowLabel = button.GetComponentInChildren<TextMeshProUGUI>();
                    if (rowLabel != null) { rowLabel.enableWordWrapping = false; rowLabel.fontSize = 2.35f * TextScale; rowLabel.fontStyle = FontStyles.Bold; }
                    SetButtonTint(button, selected
                        ? new Color(0.25f, 0.15f, 0.43f, 1f)
                        : new Color(0.055f, 0.09f, 0.16f, 1f));
                    _rowButtons.Add(button);
                }

                var selectedRequest = visible[_selectedIndex];
                _ = LoadSelectedArtwork(selectedRequest);
                if (_detail != null)
                {
                    _detail.text = (_showingBlocklist ? "♫  BLOCKLIST" : _showingHistory ? "♫  RECENT SONGS" : "♫  SELECTED REQUEST") +
                        "\n\n<b>" + Escape(selectedRequest.Song, 90) +
                        "</b>\n\nREQUESTED BY\n" + Escape(selectedRequest.Requester, 40) +
                        "\n\nPLATFORM  /  " + Escape(selectedRequest.Provider.ToUpperInvariant(), 18) +
                        "\nMAP KEY  /  " + Escape(selectedRequest.Key, 18) +
                        (_showingBlocklist ? "\n\nSTATUS  /  BLOCKED\nWOULD YOU LIKE TO UNBLOCK THIS SONG?"
                            : _showingHistory ? "\n\nSTATUS  /  " + Escape(selectedRequest.Status.ToUpperInvariant(), 18) : "");
                }
                if (_showingBlocklist)
                {
                    SetActionButtons(!_actionInProgress);
                    SetButtonLabel(_yesButton, "YES, UNBLOCK");
                    SetButtonLabel(_noButton, "NO, BACK");
                    if (_yesButton != null) _yesButton.interactable = !_actionInProgress;
                    if (_noButton != null) _noButton.interactable = !_actionInProgress;
                }
                else
                {
                    SetButtonLabel(_yesButton, selectedRequest.Status == "playing" ? "READY" : "YES  /  DOWNLOAD");
                    SetButtonLabel(_noButton, "NO  /  REMOVE");
                    SetActionButtons(!_showingHistory && !_actionInProgress && selectedRequest.Status != "playing");
                }
                if (_blockSelectedButton != null) { var showBlock = !_showingHistory && !_showingBlocklist && !_actionInProgress && selectedRequest.Status != "playing"; _blockSelectedButton.gameObject.SetActive(showBlock); _blockSelectedButton.interactable = showBlock; }
                if (_status != null && !_actionInProgress)
                    _status.text = "Showing " + (start + 1) + "–" + end + " of " + visible.Count +
                        (_showingHistory ? " saved songs" : " queued requests");
            }

            if (_previousPageButton != null) _previousPageButton.gameObject.SetActive(false);
            if (_nextPageButton != null) _nextPageButton.gameObject.SetActive(false);
            if (_queueContent != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_queueContent);
            if (_queueScroll != null) _queueScroll.vertical = true;
        }

        private void SetActionButtons(bool enabled) { if (_yesButton != null) { _yesButton.gameObject.SetActive(enabled); _yesButton.interactable = enabled; } if (_noButton != null) { _noButton.gameObject.SetActive(enabled); _noButton.interactable = enabled; } }

        private static string JsonEscape(string value)
        {
            return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        private static void SetButtonLabel(Button? button, string label)
        {
            if (button == null) return;
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            if (text != null) text.text = label;
        }

        private async Task SendQueueControl(HttpMethod method, string path, string? json = null)
        {
            using (var request = new HttpRequestMessage(method, ApiBase + path))
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                    "Bearer", RiftPulsePairingViewController.DeviceCredential);
                if (json != null)
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        var message = Regex.Match(body, "\"message\"\\s*:\\s*\"([^\"]*)\"");
                        throw new InvalidOperationException(message.Success ? message.Groups[1].Value
                            : "Queue action returned HTTP " + (int)response.StatusCode + ".");
                    }
                }
            }
        }

        private void RequestClearQueueConfirmation()
        {
            if (_actionInProgress) return;
            _clearConfirmation = !_clearConfirmation;
            RenderQueue();
        }

        private async Task ConfirmClearQueue()
        {
            if (_actionInProgress) return;
            _actionInProgress = true;
            try
            {
                await SendQueueControl(HttpMethod.Delete, "/device/song-requests/queue").ConfigureAwait(false);
                MainThread(() =>
                {
                    _requests.Clear();
                    _selectedIndex = -1;
                    _currentPage = 0;
                    _clearConfirmation = false;
                    _actionInProgress = false;
                    if (_status != null) _status.text = "All active song requests were cleared.";
                    RenderQueue();
                });
            }
            catch (Exception ex)
            {
                var message = ex.Message;
                MainThread(() =>
                {
                    _actionInProgress = false;
                    if (_status != null) _status.text = "Could not clear queue: " + message;
                    RenderQueue();
                });
            }
        }

        private async Task ToggleQueueOpen()
        {
            if (_actionInProgress) return;
            var nextOpen = !_queueOpen;
            _actionInProgress = true;
            try
            {
                await SendQueueControl(new HttpMethod("PATCH"), "/device/song-requests/settings",
                    "{\"queueOpen\":" + (nextOpen ? "true" : "false") + "}").ConfigureAwait(false);
                MainThread(() =>
                {
                    _queueOpen = nextOpen;
                    _actionInProgress = false;
                    if (_status != null) _status.text = nextOpen
                        ? "Queue is open. New viewer requests are accepted."
                        : "Queue is closed. Incoming requests are blocked.";
                    RenderQueue();
                });
            }
            catch (Exception ex)
            {
                var message = ex.Message;
                MainThread(() =>
                {
                    _actionInProgress = false;
                    if (_status != null) _status.text = "Could not change queue state: " + message;
                    RenderQueue();
                });
            }
        }

        private void RequestBlockConfirmation()
        {
            if (_actionInProgress || _showingHistory || _showingBlocklist ||
                _selectedIndex < 0 || _selectedIndex >= _requests.Count) return;
            _blockConfirmation = true;
            RenderQueue();
        }

        private async Task BlockSelected()
        {
            if (_actionInProgress || _showingHistory || _showingBlocklist ||
                _selectedIndex < 0 || _selectedIndex >= _requests.Count) return;
            var item = _requests[_selectedIndex];
            if (!Regex.IsMatch(item.Key, "^[a-fA-F0-9]{5,8}$")) return;
            _actionInProgress = true;
            _blockConfirmation = false;
            try
            {
                var body = "{\"beatsaverKey\":\"" + JsonEscape(item.Key) +
                    "\",\"songName\":\"" + JsonEscape(item.Song) + "\"}";
                await SendQueueControl(HttpMethod.Post, "/device/song-requests/blocklist", body).ConfigureAwait(false);
                MainThread(() =>
                {
                    _requests.RemoveAll(value => value.Key.Equals(item.Key, StringComparison.OrdinalIgnoreCase));
                    _blocklistRequests.RemoveAll(value => value.Key.Equals(item.Key, StringComparison.OrdinalIgnoreCase));
                    _blocklistRequests.Add(item);
                    _selectedIndex = -1;
                    _actionInProgress = false;
                    if (_status != null) _status.text = "Song blocked. Future requests for this map will be rejected.";
                    RenderQueue();
                });
            }
            catch (Exception ex)
            {
                var message = ex.Message;
                MainThread(() =>
                {
                    _actionInProgress = false;
                    if (_status != null) _status.text = "Could not block song: " + message;
                    RenderQueue();
                });
            }
        }

        private async Task UnblockSelected()
        {
            if (_actionInProgress || _selectedIndex < 0 || _selectedIndex >= _blocklistRequests.Count) return;
            var item = _blocklistRequests[_selectedIndex];
            _actionInProgress = true;
            try
            {
                await SendQueueControl(HttpMethod.Delete,
                    "/device/song-requests/blocklist/" + Uri.EscapeDataString(item.Key)).ConfigureAwait(false);
                MainThread(() =>
                {
                    _blocklistRequests.RemoveAll(value => value.Key.Equals(item.Key, StringComparison.OrdinalIgnoreCase));
                    _selectedIndex = -1;
                    _actionInProgress = false;
                    if (_status != null) _status.text = "Song unblocked. Viewers may request it again.";
                    RenderQueue();
                });
            }
            catch (Exception ex)
            {
                var message = ex.Message;
                MainThread(() =>
                {
                    _actionInProgress = false;
                    if (_status != null) _status.text = "Could not unblock song: " + message;
                    RenderQueue();
                });
            }
        }

        private async Task RefreshQueue()
        {
            if (_polling || _panel == null) return;
            _polling = true;
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, ApiBase + "/device/song-requests"))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", RiftPulsePairingViewController.DeviceCredential);
                    using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                    {
                        var payload = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Queue unavailable (HTTP " + (int)response.StatusCode + ").");
                        var enabledMatch = Regex.Match(payload, "\\\"enabled\\\"\\s*:\\s*(true|false)");
                        if (enabledMatch.Success)
                        {
                            var moduleEnabled = enabledMatch.Groups[1].Value == "true";
                            MainThread(() =>
                            {
                                _moduleEnabled = moduleEnabled;
                                if (_panel != null && _panel.gameObject != null)
                                    _panel.gameObject.SetActive(moduleEnabled);
                            });
                        }
                        var arrayStart = payload.IndexOf("\"requests\"", StringComparison.Ordinal);
                        arrayStart = arrayStart < 0 ? -1 : payload.IndexOf('[', arrayStart);
                        var arrayEnd = FindArrayEnd(payload, arrayStart);
                        if (arrayEnd < 0) throw new InvalidOperationException("Queue response could not be read.");
                        var next = new List<SongRequest>();
                        var cursor = arrayStart + 1;
                        while (cursor < arrayEnd)
                        {
                            while (cursor < arrayEnd && (char.IsWhiteSpace(payload[cursor]) || payload[cursor] == ',')) cursor++;
                            if (cursor >= arrayEnd) break;
                            if (payload[cursor] != '{') { cursor++; continue; }
                            var objectEnd = FindObjectEnd(payload, cursor);
                            if (objectEnd < 0 || objectEnd > arrayEnd) break;
                            var json = payload.Substring(cursor, objectEnd - cursor + 1);
                            cursor = objectEnd + 1;
                            var item = new SongRequest {
                                Id = ReadString(json, "id"), Key = ReadString(json, "beatsaverKey"),
                                Song = ReadString(json, "songName"), Requester = ReadString(json, "requesterName"),
                                Provider = ReadString(json, "provider"), Status = ReadString(json, "status")
                            };
                            if (!string.IsNullOrEmpty(item.Id)) next.Add(item);
                        }
                        // The device queue response also includes the same
                        // recent-song history consumed by the Quest panel.
                        var history = new List<SongRequest>();
                        var historyStart = payload.IndexOf("\"history\"", StringComparison.Ordinal);
                        historyStart = historyStart < 0 ? -1 : payload.IndexOf('[', historyStart);
                        var historyEnd = FindArrayEnd(payload, historyStart);
                        if (historyEnd >= 0)
                        {
                            cursor = historyStart + 1;
                            while (cursor < historyEnd && history.Count < 50)
                            {
                                while (cursor < historyEnd && (char.IsWhiteSpace(payload[cursor]) || payload[cursor] == ',')) cursor++;
                                if (cursor >= historyEnd) break;
                                if (payload[cursor] != '{') { cursor++; continue; }
                                var objectEnd = FindObjectEnd(payload, cursor);
                                if (objectEnd < 0 || objectEnd > historyEnd) break;
                                var json = payload.Substring(cursor, objectEnd - cursor + 1);
                                cursor = objectEnd + 1;
                                var item = new SongRequest {
                                    Id = ReadString(json, "id"), Key = ReadString(json, "beatsaverKey"),
                                    Song = ReadString(json, "songName"), Requester = ReadString(json, "requesterName"),
                                    Provider = ReadString(json, "provider"), Status = ReadString(json, "status")
                                };
                                if (!string.IsNullOrEmpty(item.Id)) history.Add(item);
                            }
                        }

                        var blocklist = new List<SongRequest>();
                        var blocklistStart = payload.IndexOf("\"blocklist\"", StringComparison.Ordinal);
                        blocklistStart = blocklistStart < 0 ? -1 : payload.IndexOf('[', blocklistStart);
                        var blocklistEnd = FindArrayEnd(payload, blocklistStart);
                        if (blocklistEnd >= 0)
                        {
                            cursor = blocklistStart + 1;
                            while (cursor < blocklistEnd && blocklist.Count < 500)
                            {
                                while (cursor < blocklistEnd && (char.IsWhiteSpace(payload[cursor]) || payload[cursor] == ',')) cursor++;
                                if (cursor >= blocklistEnd) break;
                                if (payload[cursor] != '{') { cursor++; continue; }
                                var objectEnd = FindObjectEnd(payload, cursor);
                                if (objectEnd < 0 || objectEnd > blocklistEnd) break;
                                var json = payload.Substring(cursor, objectEnd - cursor + 1);
                                cursor = objectEnd + 1;
                                var item = new SongRequest {
                                    Id = ReadString(json, "id"), Key = ReadString(json, "beatsaverKey"),
                                    Song = ReadString(json, "songName"), Status = "blocked"
                                };
                                if (!string.IsNullOrEmpty(item.Key)) blocklist.Add(item);
                            }
                        }
                        var queueOpenMatch = Regex.Match(payload, "\\\"queueOpen\\\"\\s*:\\s*(true|false)");
                        var queueOpen = !queueOpenMatch.Success || queueOpenMatch.Groups[1].Value == "true";

                        var activeBeforeRefresh = _showingBlocklist ? _blocklistRequests
                            : _showingHistory ? _historyRequests : _requests;
                        var selectedId = _selectedIndex >= 0 && _selectedIndex < activeBeforeRefresh.Count
                            ? activeBeforeRefresh[_selectedIndex].Id : "";
                        MainThread(() =>
                        {
                            _requests.Clear();
                            _requests.AddRange(next);
                            _historyRequests.Clear();
                            _historyRequests.AddRange(history);
                            _blocklistRequests.Clear();
                            _blocklistRequests.AddRange(blocklist);
                            _queueOpen = queueOpen;
                            var visible = VisibleRequests;
                            _selectedIndex = string.IsNullOrEmpty(selectedId) ? -1 : visible.FindIndex(item => item.Id == selectedId);
                            _currentPage = visible.Count == 0 ? 0 : Mathf.Clamp(_selectedIndex / 4, 0, (visible.Count - 1) / 4);
                            RenderQueue();
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                var message = ex.Message;
                MainThread(() => { if (_status != null) _status.text = message; });
            }
            finally { _polling = false; }
        }

        private async Task ApproveSelected()
        {
            if (_clearConfirmation) { await ConfirmClearQueue(); return; }
            if (_blockConfirmation) { await BlockSelected(); return; }
            if (_showingBlocklist) { await UnblockSelected(); return; }
            if (_actionInProgress || _selectedIndex < 0 || _selectedIndex >= _requests.Count) return;
            var item = _requests[_selectedIndex];
            _actionInProgress = true;
            MainThread(() => { SetActionButtons(false); if (_status != null) _status.text = "Downloading " + item.Song + "..."; });
            try
            {
                await DownloadAndInstall(item).ConfigureAwait(false);
                await UpdateRequestStatus(item.Id, "downloaded").ConfigureAwait(false);
                MainThread(() =>
                {
                    if (_status != null) _status.text = "Installed. Opening " + item.Song + " in Solo > Custom Levels...";
                    _requests.RemoveAll(value => value.Id == item.Id);
                    _selectedIndex = -1;
                    RenderQueue();
                });
            }
            catch (Exception ex)
            {
                var message = "Download failed: " + ex.Message;
                MainThread(() => { if (_status != null) _status.text = message; });
            }
            finally { _actionInProgress = false; MainThread(() => RenderQueue()); }
        }

        private async Task RejectSelected()
        {
            if (_clearConfirmation) { _clearConfirmation = false; RenderQueue(); return; }
            if (_blockConfirmation) { _blockConfirmation = false; RenderQueue(); return; }
            if (_showingBlocklist) { ShowQueueTab(); return; }
            if (_actionInProgress || _selectedIndex < 0 || _selectedIndex >= _requests.Count) return;
            var item = _requests[_selectedIndex];
            _actionInProgress = true;
            SetActionButtons(false);
            try
            {
                await UpdateRequestStatus(item.Id, "rejected").ConfigureAwait(false);
                MainThread(() =>
                {
                    _requests.RemoveAll(value => value.Id == item.Id);
                    _selectedIndex = -1;
                    if (_status != null) _status.text = "Request removed from the queue.";
                    RenderQueue();
                });
            }
            catch (Exception ex) { MainThread(() => { if (_status != null) _status.text = "Could not remove request: " + ex.Message; }); }
            finally { _actionInProgress = false; MainThread(() => RenderQueue()); }
        }

        private async Task UpdateRequestStatus(string id, string status)
        {
            var json = "{\"status\":\"" + status + "\"}";
            using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), ApiBase + "/device/song-requests/" + id))
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", RiftPulsePairingViewController.DeviceCredential);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Queue update returned HTTP " + (int)response.StatusCode + ".");
                }
            }
        }

        private async Task DownloadAndInstall(SongRequest item)
        {
            if (!Regex.IsMatch(item.Key, "^[a-fA-F0-9]{5,8}$")) throw new InvalidOperationException("This request does not contain a valid BeatSaver map key.");
            var metadata = await Http.GetStringAsync("https://api.beatsaver.com/maps/id/" + Uri.EscapeDataString(item.Key)).ConfigureAwait(false);
            var urlMatch = Regex.Match(metadata, "\"downloadURL\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])+)\"");
            if (!urlMatch.Success) throw new InvalidOperationException("BeatSaver did not provide a download link.");
            var hashMatch = Regex.Match(metadata, "\"hash\"\\s*:\\s*\"([a-fA-F0-9]{40})\"");
            if (!hashMatch.Success) throw new InvalidOperationException("BeatSaver did not provide a valid song hash.");
            var mapHash = hashMatch.Groups[1].Value.ToLowerInvariant();
            // Ask the live SongCore index first. Folder names are not guaranteed
            // to retain the BeatSaver key when maps are installed by other tools.
            // SongCore reflection is marshalled to Unity's main thread.
            var existingMapCheck = new TaskCompletionSource<bool>();
            MainThread(() => existingMapCheck.TrySetResult(IsSongCoreMapInstalled(mapHash)));
            if (await existingMapCheck.Task.ConfigureAwait(false))
            {
                MainThread(() => BeginAutoOpenDownloadedSong(item, mapHash));
                return;
            }
            var customLevels = Path.Combine(Application.dataPath, "CustomLevels");
            Directory.CreateDirectory(customLevels);

            // SongCore indexes custom levels by their content hash, not the short BeatSaver map ID.
            // If that hash is already present, refresh and open it instead of extracting a duplicate.
            // RiftPulse stores PCVR maps under the BeatSaver key folder name;
            // SongCore's SHA-1 hash is stored in the archive metadata, not the folder prefix.
            var existingSongDirectory = Directory.GetDirectories(customLevels, item.Key + "*")
                .FirstOrDefault(path =>
                    File.Exists(Path.Combine(path, "Info.dat")) ||
                    File.Exists(Path.Combine(path, "info.dat")));
            // A folder containing Info.dat is not proof that SongCore indexed
            // the map. If the hash lookup above failed, replace this stale or
            // partial install instead of claiming it is ready and trying to open
            // a level that does not exist in SongCore's collection.
            if (!string.IsNullOrEmpty(existingSongDirectory))
            {
                try { Directory.Delete(existingSongDirectory, true); }
                catch (Exception exception)
                {
                    throw new IOException("An old song folder exists but could not be replaced: " + exception.Message);
                }
            }

            var downloadUrl = ReadJsonString(urlMatch.Groups[1].Value);
            if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !(uri.Host.Equals("cdn.beatsaver.com", StringComparison.OrdinalIgnoreCase) ||
                  uri.Host.EndsWith(".beatsaver.com", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("BeatSaver returned an untrusted download host.");

            var bytes = await Http.GetByteArrayAsync(uri).ConfigureAwait(false);
            if (bytes.LongLength < 100 || bytes.LongLength > MaxDownloadBytes) throw new InvalidOperationException("The map archive has an unexpected size.");
            var safeName = Regex.Replace(item.Song ?? "BeatSaver Map", "[^a-zA-Z0-9 _-]", "").Trim();
            if (safeName.Length > 42) safeName = safeName.Substring(0, 42);
            if (safeName.Length == 0) safeName = "BeatSaver Map";
            var destination = Path.Combine(customLevels, item.Key + " (" + safeName + ")");
            var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
            if (Directory.Exists(destination) &&
                !File.Exists(Path.Combine(destination, "Info.dat")) &&
                !File.Exists(Path.Combine(destination, "info.dat")))
            {
                Directory.Delete(destination, true);
            }
            if (!Directory.Exists(destination))
            {
                Directory.CreateDirectory(destination);
                try
                {
                    using (var memory = new MemoryStream(bytes, false))
                    using (var archive = new ZipArchive(memory, ZipArchiveMode.Read, false))
                    {
                        long expandedBytes = 0;
                        foreach (var entry in archive.Entries)
                        {
                            var relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                            if (Path.IsPathRooted(relative) ||
                                relative.Split(Path.DirectorySeparatorChar).Any(part => part == ".." || part == "."))
                                throw new InvalidDataException("The BeatSaver archive contains an unsafe file path.");
                            expandedBytes += entry.Length;
                            if (expandedBytes > MaxExpandedBytes)
                                throw new InvalidDataException("The extracted song exceeds the 700 MB safety limit.");
                            var target = Path.GetFullPath(Path.Combine(destination, relative));
                            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("The BeatSaver archive contains an unsafe file path.");
                            if (string.IsNullOrEmpty(entry.Name))
                            {
                                Directory.CreateDirectory(target);
                                continue;
                            }
                            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                            using (var input = entry.Open())
                            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                                await input.CopyToAsync(output).ConfigureAwait(false);
                        }
                    }

                    var infoPath = File.Exists(Path.Combine(destination, "Info.dat"))
                        ? Path.Combine(destination, "Info.dat")
                        : File.Exists(Path.Combine(destination, "info.dat"))
                            ? Path.Combine(destination, "info.dat")
                            : Directory.GetFiles(destination, "Info.dat", SearchOption.AllDirectories)
                                .Concat(Directory.GetFiles(destination, "info.dat", SearchOption.AllDirectories))
                                .FirstOrDefault();
                    if (string.IsNullOrEmpty(infoPath))
                        throw new InvalidDataException("The BeatSaver archive does not contain an Info.dat file.");
                    var songRoot = Path.GetDirectoryName(infoPath)!;
                    if (!string.Equals(songRoot, destination, StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var file in Directory.GetFiles(songRoot, "*", SearchOption.TopDirectoryOnly))
                        {
                            var target = Path.Combine(destination, Path.GetFileName(file));
                            if (File.Exists(target)) File.Delete(file);
                            else File.Move(file, target);
                        }
                        foreach (var folder in Directory.GetDirectories(songRoot, "*", SearchOption.TopDirectoryOnly))
                        {
                            var target = Path.Combine(destination, Path.GetFileName(folder));
                            if (Directory.Exists(target)) MergeDirectoryContents(folder, target);
                            else Directory.Move(folder, target);
                        }
                    }
                }
                catch
                {
                    try { if (Directory.Exists(destination)) Directory.Delete(destination, true); } catch { }
                    throw;
                }
            }
            // Do not report this request as downloaded until SongCore has
            // indexed the exact BeatSaver hash. Extraction and Info.dat alone
            // are not sufficient: Beat Saber can still omit a malformed map.
            var indexed = false;
            MainThread(() =>
            {
                if (!TryRefreshSongCore())
                    Debug.LogWarning("[RiftPulse] Could not start SongCore refresh after extracting " + item.Key);
            });

            // SongCore/Unity reflection must run on Beat Saber's main thread.
            // Poll through the panel's main-thread queue rather than calling
            // IL2CPP-backed APIs from this asynchronous download worker.
            for (var attempt = 0; !indexed && attempt < 90; attempt++)
            {
                var indexCheck = new TaskCompletionSource<bool>();
                MainThread(() => indexCheck.TrySetResult(IsSongCoreMapInstalled(mapHash)));
                indexed = await indexCheck.Task.ConfigureAwait(false);
                if (!indexed) await Task.Delay(500).ConfigureAwait(false);
            }
            if (!indexed)
                throw new InvalidDataException(
                    "The song files were extracted, but SongCore did not index this map. " +
                    "The request was left queued so you can retry after checking the song files.");

            MainThread(() => BeginAutoOpenDownloadedSong(item, mapHash));
        }

        private static void MergeDirectoryContents(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.TopDirectoryOnly))
            {
                var target = Path.Combine(destination, Path.GetFileName(file));
                if (File.Exists(target)) File.Delete(file);
                else File.Move(file, target);
            }
            foreach (var folder in Directory.GetDirectories(source, "*", SearchOption.TopDirectoryOnly))
            {
                var target = Path.Combine(destination, Path.GetFileName(folder));
                if (Directory.Exists(target)) MergeDirectoryContents(folder, target);
                else Directory.Move(folder, target);
            }
            if (Directory.Exists(source)) Directory.Delete(source, true);
        }

        private static Type? GetSongCoreLoaderType()
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "SongCore");
            if (assembly == null)
            {
                // SongCore is an IPA plugin, not a compile-time dependency of
                // RiftPulse. Some launchers defer loading it until first use,
                // so explicitly resolve the installed plugin from Beat Saber's
                // Plugins directory rather than waiting forever on AppDomain.
                var candidates = new[]
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "SongCore.dll"),
                    Path.Combine(Environment.CurrentDirectory, "Plugins", "SongCore.dll")
                };
                foreach (var path in candidates)
                {
                    if (!File.Exists(path)) continue;
                    try { assembly = Assembly.LoadFrom(path); break; }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("[RiftPulse] Could not load SongCore plugin: " + exception.Message);
                    }
                }
            }
            return assembly?.GetType("SongCore.Loader", false);
        }

        private static object? GetSongCoreLoaderInstance(Type loader)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            // SongCore 3.15.3 exposes Instance as a static field, not a property.
            // Keep the property fallback for older releases.
            return loader.GetField("Instance", flags)?.GetValue(null)
                ?? loader.GetProperty("Instance", flags)?.GetValue(null, null);
        }

        private static bool TryRefreshSongCore()
        {
            try
            {
                var loader = GetSongCoreLoaderType();
                var instance = loader == null ? null : GetSongCoreLoaderInstance(loader);
                var refresh = loader?.GetMethod("RefreshSongs",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(bool) }, null);
                if (instance == null || refresh == null) return false;
                refresh.Invoke(instance, new object[] { false });
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] SongCore refresh failed: " + exception.Message);
                return false;
            }
        }

        private static bool IsSongCoreMapInstalled(string mapHash)
        {
            try
            {
                var loader = GetSongCoreLoaderType();
                if (loader == null) return false;
                // SongCore exposes load-state, pack, and hash lookup as static members.
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                var loaded = loader.GetProperty("AreSongsLoaded", flags)?.GetValue(null, null) as bool? ?? false;
                var loading = loader.GetProperty("AreSongsLoading", flags)?.GetValue(null, null) as bool? ?? false;
                if (!loaded || loading) return false;
                var lookup = loader.GetMethod("GetLevelByHash", flags, null, new[] { typeof(string) }, null);
                return lookup?.Invoke(null, new object[] { mapHash }) != null;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] SongCore installed-map lookup failed: " + exception.Message);
                return false;
            }
        }
        private static void BeginAutoOpenDownloadedSong(SongRequest item, string mapHash)
        {
            _pendingSongHash = mapHash;
            _pendingSongName = item.Song;
            _pendingSongAutoOpen = true;
            _songRefreshAttempts = 0;
            _nextSongAttemptAt = 0f;
            _nextSongRefreshAt = 0f;
            TryRefreshSongCore();
            _songRefreshAttempts = 1;
            _nextSongRefreshAt = Time.realtimeSinceStartup + 5f;
            if (_instance != null && _instance._status != null)
                _instance._status.text = "Installed. Refreshing the song list before opening it...";
        }

        private void TryOpenPendingDownloadedSong()
        {
            if (!_pendingSongAutoOpen || string.IsNullOrEmpty(_pendingSongHash)) return;
            var now = Time.realtimeSinceStartup;
            if (now < _nextSongAttemptAt) return;
            _nextSongAttemptAt = now + 1f;

            try
            {
                var loader = GetSongCoreLoaderType();
                if (loader == null)
                {
                    if (_status != null) _status.text = "Song installed. Waiting for the SongCore plugin...";
                    return;
                }

                // SongCore 3.x exposes loading state, level lookup and the custom
                // pack on Loader.Instance (instance members), not static members.
                var instance = GetSongCoreLoaderInstance(loader);
                if (instance == null)
                {
                    if (_status != null) _status.text = "Song installed. Waiting for SongCore...";
                    return;
                }
                const BindingFlags staticFlags = BindingFlags.Public | BindingFlags.Static;
                var isLoading = loader.GetProperty("AreSongsLoading", staticFlags)
                    ?.GetValue(null, null) as bool? ?? false;
                var songsLoaded = loader.GetProperty("AreSongsLoaded", staticFlags)
                    ?.GetValue(null, null) as bool? ?? false;
                if (isLoading || !songsLoaded) return;

                var getLevel = loader.GetMethod("GetLevelByHash", staticFlags, null, new[] { typeof(string) }, null);
                var level = getLevel?.Invoke(null, new object[] { _pendingSongHash });
                var pack = loader.GetProperty("CustomLevelsPack", staticFlags)
                    ?.GetValue(null, null);
                if (level == null || pack == null)
                {
                    if (now >= _nextSongRefreshAt)
                    {
                        TryRefreshSongCore();
                        _songRefreshAttempts++;
                        _nextSongRefreshAt = now + Mathf.Min(12f, 3f + _songRefreshAttempts);
                    }
                    return;
                }

                var mainFlow = Resources.FindObjectsOfTypeAll<MainFlowCoordinator>()
                    .FirstOrDefault(value => value != null && value.gameObject != null && value.gameObject.activeInHierarchy);
                // Do not interrupt a currently running map; wait for MainMenu.
                if (mainFlow == null)
                {
                    if (_status != null)
                        _status.text = "Song ready. It will open automatically when Beat Saber returns to the menu.";
                    return;
                }

                var soloField = typeof(MainFlowCoordinator).GetField(
                    "_soloFreePlayFlowCoordinator", BindingFlags.Instance | BindingFlags.NonPublic);
                var soloFlow = soloField?.GetValue(mainFlow);
                if (soloFlow == null) return;

                var stateType = typeof(LevelSelectionFlowCoordinator).GetNestedType(
                    "State", BindingFlags.Public | BindingFlags.NonPublic);
                if (stateType == null) return;
                // Enter the custom-level pack first. Selecting the concrete level
                // is deferred until Beat Saber has activated its collection controller.
                var state = Activator.CreateInstance(stateType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { pack }, CultureInfo.InvariantCulture);
                if (state == null) return;

                var setup = typeof(LevelSelectionFlowCoordinator).GetMethod(
                    "Setup", BindingFlags.Instance | BindingFlags.Public);
                var present = typeof(MainFlowCoordinator).GetMethod(
                    "PresentFlowCoordinatorOrAskForTutorial", BindingFlags.Instance | BindingFlags.Public);
                if (setup == null || present == null) return;

                setup.Invoke(soloFlow, new[] { state });
                present.Invoke(mainFlow, new[] { soloFlow });
                _pendingSongSelectionLevel = level;
                _pendingSongSelectionFlow = soloFlow;

                _pendingSongAutoOpen = false;
                if (_status != null) _status.text = "Opening " + _pendingSongName + " in Custom Songs...";
                _pendingSongHash = "";
                _pendingSongName = "";
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] Could not open downloaded song automatically yet: " + exception.Message);
            }
        }

        private void TrySelectPendingDownloadedSong()
        {
            if (_pendingSongSelectionLevel == null || _pendingSongSelectionFlow == null) return;
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var flow = _pendingSongSelectionFlow;
                var flowGameObject = flow.GetType().GetProperty("gameObject", flags)?.GetValue(flow, null) as GameObject;
                if (flowGameObject == null || !flowGameObject.activeInHierarchy) return;

                // These controllers are declared on private base-class members
                // in some Beat Saber builds. Type.GetField on the concrete type
                // alone does not return private fields inherited from a base.
                object? navigation = null;
                for (var type = flow.GetType(); type != null && navigation == null; type = type.BaseType)
                {
                    navigation = type.GetProperty("levelSelectionNavigationController", flags | BindingFlags.DeclaredOnly)
                        ?.GetValue(flow, null);
                    navigation ??= type.GetField("_levelSelectionNavigationController", flags | BindingFlags.DeclaredOnly)
                        ?.GetValue(flow);
                }
                if (navigation == null) return;

                object? collectionNavigation = null;
                for (var type = navigation.GetType(); type != null && collectionNavigation == null; type = type.BaseType)
                {
                    collectionNavigation = type.GetField("_levelCollectionNavigationController",
                        flags | BindingFlags.DeclaredOnly)?.GetValue(navigation);
                    collectionNavigation ??= type.GetProperty("levelCollectionNavigationController",
                        flags | BindingFlags.DeclaredOnly)?.GetValue(navigation, null);
                    var getter = type.GetMethod("__cordl_internal_get__levelCollectionNavigationController",
                        flags | BindingFlags.DeclaredOnly);
                    collectionNavigation ??= getter?.Invoke(navigation, null);
                }
                if (collectionNavigation == null) return;
                var selectLevel = collectionNavigation.GetType().GetMethod("SelectLevel", flags, null,
                    new[] { _pendingSongSelectionLevel.GetType().BaseType ?? _pendingSongSelectionLevel.GetType() }, null);
                if (selectLevel == null)
                    selectLevel = collectionNavigation.GetType().GetMethods(flags).FirstOrDefault(method =>
                    {
                        var parameters = method.GetParameters();
                        return method.Name == "SelectLevel" && parameters.Length == 1 &&
                            parameters[0].ParameterType.IsInstanceOfType(_pendingSongSelectionLevel);
                    });
                if (selectLevel == null) return;

                selectLevel.Invoke(collectionNavigation, new[] { _pendingSongSelectionLevel });
                _pendingSongSelectionLevel = null;
                _pendingSongSelectionFlow = null;
                if (_status != null) _status.text = "Selected the requested song in Custom Songs.";
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] Waiting to select requested custom song: " + exception.Message);
            }
        }

        private static void MainThread(Action action)
        {
            if (_instance != null) _instance._pendingUi.Enqueue(action);
        }

        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _pendingUi = new System.Collections.Concurrent.ConcurrentQueue<Action>();

        private void LateUpdate()
        {
            while (_pendingUi.TryDequeue(out var action))
            {
                try { action(); } catch { }
            }
            TryOpenPendingDownloadedSong();
            TrySelectPendingDownloadedSong();
        }

        private static int FindArrayEnd(string json, int start)
        {
            if (start < 0 || start >= json.Length || json[start] != '[') return -1;
            var depth = 0; var inString = false; var escaped = false;
            for (var i = start; i < json.Length; i++)
            {
                var ch = json[i];
                if (inString) { if (escaped) escaped = false; else if (ch == '\\') escaped = true; else if (ch == '"') inString = false; continue; }
                if (ch == '"') inString = true; else if (ch == '[') depth++; else if (ch == ']' && --depth == 0) return i;
            }
            return -1;
        }

        private static int FindObjectEnd(string json, int start)
        {
            if (start < 0 || start >= json.Length || json[start] != '{') return -1;
            var depth = 0; var inString = false; var escaped = false;
            for (var i = start; i < json.Length; i++)
            {
                var ch = json[i];
                if (inString) { if (escaped) escaped = false; else if (ch == '\\') escaped = true; else if (ch == '"') inString = false; continue; }
                if (ch == '"') inString = true; else if (ch == '{') depth++; else if (ch == '}' && --depth == 0) return i;
            }
            return -1;
        }

        private static string ReadString(string json, string key)
        {
            var match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            return match.Success ? ReadJsonString(match.Groups[1].Value) : "";
        }

        private static string ReadJsonString(string value)
        {
            return value.Replace("\\n", " ").Replace("\\r", " ").Replace("\\t", " ")
                .Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        private static string Escape(string value, int max)
        {
            if (value == null) return "";
            if (value.Length > max) value = value.Substring(0, max);
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                .Replace("\r", " ").Replace("\n", " ");
        }

        private void DestroyPanel()
        {
            if (_panel != null) Destroy(_panel.gameObject);
            _panel = null;
            _header = null;
            _detail = null;
            _detailCardBackground = null;
            _detailArtwork = null;
            _backButton = null;
            _status = null;
            _queueContent = null;
            _queueViewport = null;
            _queueScroll = null;
            _yesButton = null;
            _noButton = null;
            _refreshButton = null;
            _queueTabButton = null;
            _historyTabButton = null;
            _previousPageButton = null;
            _nextPageButton = null;
            _rowButtons.Clear();
        }
    }
}
