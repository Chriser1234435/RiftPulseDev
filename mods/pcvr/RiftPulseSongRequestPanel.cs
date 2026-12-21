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
using Newtonsoft.Json.Linq;

namespace RiftPulse.Pcvr
{
    internal sealed class RiftPulseSongRequestPanel : MonoBehaviour
    {
        private const string ApiBase = "https://app.riftpulse.me/api/v1";
        private const long MaxDownloadBytes = 100L * 1024L * 1024L;
        private const long MaxExpandedBytes = 700L * 1024L * 1024L;
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        private static readonly HttpClient DownloadHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        private static RiftPulseSongRequestPanel? _instance;
        private static bool _activeGameplayProfile;
        private static bool _profileInitialized;
        private static bool? _settingsProfileOverride;
        private static string _pendingSongHash = "";
        private static string _pendingSongName = "";
        private static bool _pendingSongAutoOpen;
        private static bool _pendingSongFlowPresented;
        private static bool _pendingSongAddedToPlaylist;
        private static float _nextSongAttemptAt;
        private static float _nextSessionPlaylistAttemptAt;
        private static object? _sessionPlaylist;
        private static bool _sessionPlaylistCleanupComplete;

        // The default BSR preset sits above the information panel on the right.
        // It is a fixed placement preset in the XR origin frame, not a gaze target.
        private static readonly Vector3 DefaultPanelOffset = RiftPulsePcvrDefaults.BsrPanelPosition;
        private static readonly Vector3 DefaultPanelRotation = RiftPulsePcvrDefaults.BsrPanelRotation;
        private static readonly Quaternion DefaultPanelRotationOffset = RiftPulsePcvrDefaults.BsrPanelRotationOffset;

        private sealed class SongRequest
        {
            public string Id = "";
            public string Key = "";
            public string Song = "";
            public string Requester = "";
            public string Provider = "";
            public string Status = "";
            public string ResultCode = "";
        }

        private sealed class MapDifficultyInfo
        {
            public string Label = "";
            public string Nps = "";
            public string Color = "DCE7FF";
            public int Rank;
            public string Characteristic = "";
        }

        private sealed class MapMetadataInfo
        {
            public readonly List<MapDifficultyInfo> Difficulties = new List<MapDifficultyInfo>();
            public Sprite? CoverSprite;
            public Texture2D? CoverTexture;
            public bool Failed;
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
        private readonly Dictionary<string, MapMetadataInfo> _mapMetadata =
            new Dictionary<string, MapMetadataInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _mapMetadataLoading =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<SongRequest> _requests = new List<SongRequest>();
        private readonly List<SongRequest> _historyRequests = new List<SongRequest>();
        private readonly List<SongRequest> _blocklistRequests = new List<SongRequest>();
        private Button? _yesButton;
        private Button? _noButton;
        private Button? _refreshButton;
        private Button? _historyTabButton;
        private Button? _clearQueueButton;
        private Button? _queueToggleButton;
        private Button? _blocklistButton;
        private Button? _backButton;
        private Button? _blockSelectedButton;
        private Button? _previousPageButton;
        private Button? _nextPageButton;
        private int _selectedIndex = -1;
        private bool _showingHistory;
        private bool _showingBlocklist;
        private bool _queueOpen = true;
        private bool _clearConfirmation;
        private bool _blockConfirmation;
        private float _nextPollAt;
        private bool _polling;
        private bool _moduleEnabled = true;
        private bool _panelOpenRequested;
        private float _gameplayPanelReadyAt;
        private bool _actionInProgress;
        private Vector3 _panelOffset = DefaultPanelOffset;
        private Quaternion _panelRotationOffset = DefaultPanelRotationOffset;
        private Vector3 _panelEulerRotation = new Vector3(0f, 180f, 0f);
        private float _panelWidth = 180f;
        private float _panelHeight = 112f;
        private Vector3 _lastPersistedPosition;
        private Quaternion _lastPersistedRotation = Quaternion.identity;
        // A panel pose is expressed in the XR-origin basis that existed when
        // the panel was created. Camera.main can be replaced during menu/game
        // transitions; using the new camera to decode the old world pose
        // corrupts the saved offsets and makes the panel jump on next launch.
        private Vector3 _poseAnchor;
        private Vector3 _poseRight = Vector3.right;
        private Vector3 _poseForward = Vector3.forward;
        private Quaternion _poseBaseRotation = Quaternion.identity;
        private bool _poseBasisCaptured;
        private bool _pendingProfilePoseApply;
        private string _lastQueuePayload = string.Empty;
        private float _nextPoseSaveAt;
        private string _lastQueueError = "";
        private int _lastLoggedQueueCount = -1;
        private bool? _lastLoggedModuleEnabled;
        private bool _scrollToNewestAfterRender;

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
            _activeGameplayProfile = RiftPulsePcvrSceneContext.CurrentIsGameplayScene;
            _profileInitialized = true;
            var host = new GameObject("RiftPulse BSR Queue Driver");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<RiftPulseSongRequestPanel>();
            var modules = RiftPulsePcvrConfigStore.Data.modules;
            _instance._moduleEnabled = !modules.initialized || modules.bsr;
            _instance.LoadPanelPose();
            EnsureSessionPlaylist();
        }

        internal static void SetModuleEnabled(bool enabled)
        {
            Initialize();
            var panel = _instance;
            if (panel == null) return;
            panel._moduleEnabled = enabled;
            if (!enabled)
            {
                panel._panelOpenRequested = false;
                panel._gameplayPanelReadyAt = 0f;
                if (panel._panel != null && panel._panel.gameObject.activeSelf)
                    panel._panel.gameObject.SetActive(false);
                return;
            }

            // Module enable starts the request service; it must not create a
            // large queue FloatingScreen during a song/scene transition.
            panel._nextPollAt = Time.realtimeSinceStartup + 3.0f;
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
                panel.PersistDraggedPose(force: true);
                panel.SavePanelPose();
            }
            _activeGameplayProfile = gameplay;
            _profileInitialized = true;
            if (panel == null) return;
            panel._panelOffset = DefaultPanelOffset;
            panel._panelEulerRotation = DefaultPanelRotation;
            panel._panelRotationOffset = DefaultPanelRotationOffset;
            panel._panelWidth = 180f;
            panel._panelHeight = 112f;
            panel.LoadPanelPose();
            panel.SavePanelPose();
            panel.DestroyPanel();
            // If the player explicitly opened the queue, rebuild only after
            // the new placement profile and XR camera have settled.
            panel._gameplayPanelReadyAt = Time.realtimeSinceStartup + 2.25f;
            if (panel._panelOpenRequested)
                panel._nextPollAt = panel._gameplayPanelReadyAt;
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

        public static float PanelX { get { Initialize(); return _instance != null ? _instance._panelOffset.x : DefaultPanelOffset.x; } set { UpdatePanelPreference(panel => panel._panelOffset.x = Mathf.Clamp(value, -5f, 5f)); } }
        public static float PanelY { get { Initialize(); return _instance != null ? _instance._panelOffset.y : DefaultPanelOffset.y; } set { UpdatePanelPreference(panel => panel._panelOffset.y = Mathf.Clamp(value, -4f, 4f)); } }
        public static float PanelZ { get { Initialize(); return _instance != null ? _instance._panelOffset.z : DefaultPanelOffset.z; } set { UpdatePanelPreference(panel => panel._panelOffset.z = Mathf.Clamp(value, 0.3f, 8f)); } }
        public static float PanelWidth { get { Initialize(); return _instance != null ? _instance._panelWidth : 180f; } set { UpdatePanelPreference(panel => panel._panelWidth = Mathf.Clamp(value, 60f, 240f)); } }
        public static float PanelHeight { get { Initialize(); return _instance != null ? _instance._panelHeight : 112f; } set { UpdatePanelPreference(panel => panel._panelHeight = Mathf.Clamp(value, 40f, 180f)); } }
        public static float PanelRotationX { get { Initialize(); return _instance != null ? _instance._panelEulerRotation.x : 0f; } set { UpdatePanelPreference(panel => panel._panelEulerRotation.x = Mathf.Clamp(value, -180f, 180f)); } }
        public static float PanelRotationY { get { Initialize(); return _instance != null ? _instance._panelEulerRotation.y : 180f; } set { UpdatePanelPreference(panel => panel._panelEulerRotation.y = Mathf.Clamp(value, 0f, 360f)); } }
        public static float PanelRotationZ { get { Initialize(); return _instance != null ? _instance._panelEulerRotation.z : 0f; } set { UpdatePanelPreference(panel => panel._panelEulerRotation.z = Mathf.Clamp(value, -180f, 180f)); } }

        private static void UpdatePanelPreference(Action<RiftPulseSongRequestPanel> update)
        {
            Initialize();
            var panel = _instance;
            if (panel == null) return;
            // A settings change must not discard a drag that happened inside
            // the normal pose-save throttle window.
            if (panel._panel != null) panel.PersistDraggedPose(force: true);
            update(panel);
            panel.SavePanelPose();
            if (panel._panel == null) return;
            var camera = Camera.main;
            if (camera != null)
            {
                var cameraTransform = camera.transform;
                panel.CapturePoseBasis(cameraTransform);
                var position = panel._poseAnchor
                    + panel._poseRight * panel._panelOffset.x
                    + Vector3.up * panel._panelOffset.y
                    + panel._poseForward * panel._panelOffset.z;
                panel._panel.ScreenPosition = position;
                panel._panel.ScreenRotation =
                    panel._poseBaseRotation * panel._panelRotationOffset;
            }
            panel.RelayoutPanel();
            panel.RenderQueue();
        }

        public static void Shutdown()
        {
            if (_instance == null) return;
            // Flush the final controller-dragged transform even if shutdown
            // happens inside the normal 250 ms persistence throttle window.
            _instance.PersistDraggedPose(force: true);
            _instance.SavePanelPose();
            _instance.DestroyPanel();
            Destroy(_instance.gameObject);
            _instance = null;
        }

        public static void Show()
        {
            Initialize();
            if (_instance == null || !_instance._moduleEnabled) return;
            _instance._panelOpenRequested = true;
            _instance._gameplayPanelReadyAt = 0f;
            _instance.EnsurePanel();
            if (_instance._panel != null) _instance._panel.gameObject.SetActive(_instance._moduleEnabled);
            _instance._showingHistory = false;
            _instance._showingBlocklist = false;
            _instance._clearConfirmation = false;
            _instance._selectedIndex = -1;
            _instance.RenderQueue();
            _instance._nextPollAt = 0f;
            _ = _instance.RefreshQueue();
        }

        public static void Recenter()
        {
            Initialize();
            if (_instance == null) return;
            // Flush the current custom pose, then explicitly select the named
            // default preset. Recenter must not mean "in front of current gaze".
            _instance.PersistDraggedPose(force: true);
            _instance.DestroyPanel();
            _instance._panelOffset = DefaultPanelOffset;
            _instance._panelEulerRotation = DefaultPanelRotation;
            _instance._panelRotationOffset = DefaultPanelRotationOffset;
            _instance._panelWidth = 180f;
            _instance._panelHeight = 112f;
            _instance.SavePanelPose();
            Show();
        }

        private void Update()
        {
            var gameplayProfile = _settingsProfileOverride ?? RiftPulsePcvrSceneContext.CurrentIsGameplayScene;
            if (!_profileInitialized)
            {
                _activeGameplayProfile = gameplayProfile;
                _profileInitialized = true;
            }
            else if (gameplayProfile != _activeGameplayProfile)
            {
                PersistDraggedPose(force: true);
                SavePanelPose();
                _activeGameplayProfile = gameplayProfile;
                _panelOffset = DefaultPanelOffset;
                _panelEulerRotation = DefaultPanelRotation;
                _panelRotationOffset = DefaultPanelRotationOffset;
                _panelWidth = 180f;
                _panelHeight = 112f;
                LoadPanelPose();
                // Keep the detached persistent queue hierarchy alive. Rebuilding
                // its many TMP controls on every lobby/game transition was costly;
                // only recapture the XR basis and reposition/relayout the existing UI.
                _pendingProfilePoseApply = _panel != null;
                _nextPollAt = Time.realtimeSinceStartup + 0.5f;
            }
            if (_pendingProfilePoseApply && _moduleEnabled && _panel != null &&
                RiftPulsePcvrPlacementReadiness.TryGetReadyCamera(out var profileCamera))
            {
                CapturePoseBasis(profileCamera.transform);
                _panel.ScreenPosition = _poseAnchor + _poseRight * _panelOffset.x +
                    Vector3.up * _panelOffset.y + _poseForward * _panelOffset.z;
                _panel.ScreenRotation = _poseBaseRotation * _panelRotationOffset;
                RelayoutPanel();
                _lastPersistedPosition = _panel.ScreenPosition;
                _lastPersistedRotation = _panel.ScreenRotation;
                _nextPoseSaveAt = Time.realtimeSinceStartup + 0.25f;
                _pendingProfilePoseApply = false;
            }
            // A disabled module must not keep a hidden panel or poll the queue.
            // Account module settings are refreshed by the pairing watcher.
            if (!_moduleEnabled)
            {
                _panelOpenRequested = false;
                _gameplayPanelReadyAt = 0f;
                if (_panel != null && _panel.gameObject.activeSelf)
                    _panel.gameObject.SetActive(false);
                return;
            }

            // The Song Requests feed can remain active without placing a queue
            // over the player. Only Open Live Queue / Recenter creates it.
            if (!_panelOpenRequested)
            {
                _gameplayPanelReadyAt = 0f;
                if (_panel != null && _panel.gameObject.activeSelf)
                    _panel.gameObject.SetActive(false);
                if (Time.realtimeSinceStartup >= _nextPollAt && !_polling && !_actionInProgress)
                {
                    _nextPollAt = Time.realtimeSinceStartup + 3.0f;
                    _ = RefreshQueue();
                }
                return;
            }
            if (_panel == null)
            {
                if (_gameplayPanelReadyAt > 0f &&
                    Time.realtimeSinceStartup < _gameplayPanelReadyAt) return;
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
                _nextPollAt = Time.realtimeSinceStartup + 3.0f;
                _ = RefreshQueue();
            }
        }

        private void OnApplicationQuit()
        {
            PersistDraggedPose(force: true);
            SavePanelPose();
        }

        private void OnDestroy()
        {
            PersistDraggedPose(force: true);
            SavePanelPose();
        }

        private void LoadPanelPose()
        {
            var saved = RiftPulsePcvrConfigStore.GetBsrPlacement(_activeGameplayProfile);
            if (saved.initialized)
            {
                _panelOffset = new Vector3(
                    Mathf.Clamp(saved.position.x, -5f, 5f),
                    Mathf.Clamp(saved.position.y, -4f, 4f),
                    Mathf.Clamp(saved.position.z, 0.3f, 8f));
                _panelRotationOffset = saved.rotationOffset;
                _panelEulerRotation = new Vector3(
                    Mathf.Clamp(saved.rotation.x, -180f, 180f),
                    Mathf.Clamp(saved.rotation.y, 0f, 360f),
                    Mathf.Clamp(saved.rotation.z, -180f, 180f));
                if (Mathf.Abs(saved.width - 142f) < 0.01f && Mathf.Abs(saved.height - 88f) < 0.01f)
                {
                    // Migrate the previous cramped default to the new readable BSR layout.
                    _panelWidth = 180f;
                    _panelHeight = 112f;
                    SavePanelPose();
                }
                else
                {
                    _panelWidth = Mathf.Clamp(saved.width, 60f, 240f);
                    _panelHeight = Mathf.Clamp(saved.height, 40f, 180f);
                }
                return;
            }

            _panelOffset = DefaultPanelOffset;
            _panelEulerRotation = DefaultPanelRotation;
            _panelRotationOffset = DefaultPanelRotationOffset;
            _panelWidth = 180f;
            _panelHeight = 112f;
            SavePanelPose();
        }
        private void SavePanelPose()
        {
            RiftPulsePcvrConfigStore.SaveBsrPlacement(_activeGameplayProfile, _panelOffset,
                _panelRotationOffset, _panelEulerRotation, _panelWidth, _panelHeight);
        }

        private void CapturePoseBasis(Transform cameraTransform)
        {
            _poseAnchor = RiftPulsePcvrSceneContext.AnchorPosition(cameraTransform);
            _poseRight = RiftPulsePcvrSceneContext.HorizontalRight(cameraTransform);
            _poseForward = RiftPulsePcvrSceneContext.HorizontalForward(cameraTransform);
            _poseBaseRotation =
                RiftPulsePcvrSceneContext.HorizontalCameraRotation(cameraTransform) *
                Quaternion.Euler(_panelEulerRotation);
            _poseBasisCaptured = true;
        }

        private void PersistDraggedPose(bool force = false)
        {
            if (_panel == null) return;
            var position = _panel.ScreenPosition;
            var rotation = _panel.ScreenRotation;
            if (Vector3.Distance(position, _lastPersistedPosition) < 0.005f &&
                Quaternion.Angle(rotation, _lastPersistedRotation) < 0.5f) return;
            if (!force && Time.realtimeSinceStartup < _nextPoseSaveAt) return;

            // Never decode a persistent FloatingScreen against the current
            // scene camera. Beat Saber replaces cameras and XR-origin transforms
            // when switching lobby/gameplay scenes. EnsurePanel always captures
            // this basis before creating the screen, so a missing basis is unsafe.
            if (!_poseBasisCaptured) return;

            var delta = position - _poseAnchor;
            _panelOffset.x = Mathf.Clamp(Vector3.Dot(delta, _poseRight), -5f, 5f);
            _panelOffset.y = Mathf.Clamp(delta.y, -4f, 4f);
            _panelOffset.z = Mathf.Clamp(Vector3.Dot(delta, _poseForward), 0.3f, 8f);
            _panelRotationOffset = Quaternion.Inverse(_poseBaseRotation) * rotation;
            SavePanelPose();
            _lastPersistedPosition = position;
            _lastPersistedRotation = rotation;
            _nextPoseSaveAt = Time.realtimeSinceStartup + 0.25f;
        }

        private bool EnsurePanel()
        {
            if (_panel != null) return true;
            // Chat and BSR share the same settled XR-origin gate so their
            // initial world poses cannot be captured from different camera states.
            if (!RiftPulsePcvrPlacementReadiness.TryGetReadyCamera(out var camera))
                return false;
            LoadPanelPose();
            CapturePoseBasis(camera.transform);
            var position = _poseAnchor + _poseRight * _panelOffset.x +
                Vector3.up * _panelOffset.y + _poseForward * _panelOffset.z;
            // The standard 180-degree local yaw presents the canvas face toward the player.
            var rotation = _poseBaseRotation * _panelRotationOffset;
            _panel = FloatingScreen.CreateFloatingScreen(new Vector2(_panelWidth, _panelHeight), true, position, rotation, 0f, true);
            if (_panel == null) return false;
            // FloatingScreen may report a different world pose on its first frame.
            // Seed the persistence baseline now so creation is never mistaken for a drag.
            _lastPersistedPosition = _panel.ScreenPosition;
            _lastPersistedRotation = _panel.ScreenRotation;
            _pendingProfilePoseApply = false;
            _nextPoseSaveAt = Time.realtimeSinceStartup + 0.25f;
            _panel.ShowHandle = true;
            _panel.HighlightHandle = true;
            // Detach from scene-owned menu canvases before making the queue persistent.
            if (_panel.transform.parent != null)
                _panel.transform.SetParent(null, true);
            DontDestroyOnLoad(_panel.gameObject);
            var root = _panel.GetComponent<RectTransform>();

            // BSML's FloatingScreen creates its own "Background" HMUI.ImageView
            // using the MainScreenMask sprite and a fog material. That stock image
            // can render above a child surface with a bright/washed tint on fresh
            // installations. Remove only that prefab background; keep the root
            // Canvas, CurvedCanvasSettings, raycaster, and grab handle untouched.
            // FloatingScreen prefab hierarchy differs between BSML/HMUI versions.
            // Disable inherited ImageViewBase fog surfaces recursively, not only
            // a direct child literally named "Background".
            var disabledStockSurfaces = 0;
            foreach (var inheritedImage in root.GetComponentsInChildren<Image>(true))
            {
                if (inheritedImage == null || inheritedImage.gameObject.name == "RiftPulse BSR Panel Surface")
                    continue;
                if (inheritedImage is ImageViewBase ||
                    string.Equals(inheritedImage.gameObject.name, "Background", StringComparison.OrdinalIgnoreCase))
                {
                    inheritedImage.raycastTarget = false;
                    inheritedImage.enabled = false;
                    if (inheritedImage.transform != root)
                        inheritedImage.gameObject.SetActive(false);
                    disabledStockSurfaces++;
                }
            }
            Debug.Log("[RiftPulse] BSR disabled inherited HMUI background surfaces: " + disabledStockSurfaces);

            // Use a RiftPulse-owned, fully opaque surface as the only panel backing.
            // It is inserted before the controls so the queue/detail/buttons render
            // above it, and it no longer competes with BSML's stock ImageView.
            var panelSurfaceObject = new GameObject("RiftPulse BSR Panel Surface", typeof(RectTransform), typeof(Image));
            var panelSurfaceRect = panelSurfaceObject.GetComponent<RectTransform>();
            panelSurfaceRect.SetParent(root, false);
            panelSurfaceRect.anchorMin = Vector2.zero;
            panelSurfaceRect.anchorMax = Vector2.one;
            panelSurfaceRect.offsetMin = Vector2.zero;
            panelSurfaceRect.offsetMax = Vector2.zero;
            panelSurfaceRect.SetAsFirstSibling();
            var panelSurfaceImage = panelSurfaceObject.GetComponent<Image>();
            var panelSurfaceColor = new Color(0.008f, 0.012f, 0.028f, 1f);
            panelSurfaceImage.sprite = GetSolidColorSprite(panelSurfaceColor);
            panelSurfaceImage.type = Image.Type.Simple;
            panelSurfaceImage.color = Color.white;
            panelSurfaceImage.material = GetBsrUiMaterial();
            panelSurfaceImage.raycastTarget = false;
            panelSurfaceImage.SetAllDirty();
            var background = root.gameObject.GetComponent<Image>();
            if (background != null)
            {
                background.sprite = GetSolidColorSprite(new Color(0.018f, 0.028f, 0.060f, 1f));
                background.material = GetBsrUiMaterial();
                background.color = Color.white;
                background.raycastTarget = false;
            }

            _header = CreateText(root, "RiftPulse", new Vector2(-_panelWidth * 0.07f, _panelHeight * 0.5f - 5f), new Vector2(_panelWidth * 0.70f, 7f), 4.2f, TextAlignmentOptions.Center);
            _backButton = CreateButton(root, "BSR Back To Queue", "BACK", new Vector2(_panelWidth * 0.42f, _panelHeight * 0.5f - 5f), new Vector2(_panelWidth * 0.13f, _panelHeight * 0.065f), ShowQueueTab);
            SetButtonTint(_backButton, new Color(0.08f, 0.28f, 0.48f, 1f));
            _status = CreateText(root, "Connecting to the live queue...", new Vector2(0f, -_panelHeight * 0.5f + 4f), new Vector2(_panelWidth - 14f, 4f), 2.0f, TextAlignmentOptions.Center);
            var detailCardObject = new GameObject("RiftPulse BSR Detail Card", typeof(RectTransform), typeof(Image));
            var detailCardRect = detailCardObject.GetComponent<RectTransform>();
            detailCardRect.SetParent(root, false);
            detailCardRect.anchorMin = detailCardRect.anchorMax = new Vector2(0.5f, 0.5f);
            detailCardRect.pivot = new Vector2(0.5f, 0.5f);
            detailCardRect.anchoredPosition = new Vector2(_panelWidth * 0.255f, _panelHeight * 0.13f);
            detailCardRect.sizeDelta = new Vector2(_panelWidth * 0.45f, _panelHeight * 0.46f);
            _detailCardBackground = detailCardObject.GetComponent<Image>();
            _detailCardBackground.sprite = GetSolidColorSprite(new Color(0.018f, 0.032f, 0.058f, 1f));
            _detailCardBackground.material = GetBsrUiMaterial();
            _detailCardBackground.color = Color.white;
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
            _detailArtwork.material = GetBsrUiMaterial();
            _detailArtwork.sprite = GetSolidColorSprite(new Color(0.10f, 0.18f, 0.30f, 1f));
            _detailArtwork.color = Color.white;
            _detailArtwork.preserveAspect = true;
            _detailArtwork.raycastTarget = false;
            _detailArtwork.enabled = false;
            _detail = CreateText(root, "SELECT A REQUEST\n\nChoose a song to review it.", new Vector2(_panelWidth * 0.255f, _panelHeight * 0.035f), new Vector2(_panelWidth * 0.405f, _panelHeight * 0.17f), 1.9f, TextAlignmentOptions.TopLeft);

            _clearQueueButton = CreateButton(root, "BSR Clear Queue", "CLEAR QUEUE", new Vector2(-_panelWidth * 0.36f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), RequestClearQueueConfirmation);
            _historyTabButton = CreateButton(root, "BSR Recent Songs", "RECENT SONGS", new Vector2(-_panelWidth * 0.12f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), ShowHistoryTab);
            _queueToggleButton = CreateButton(root, "BSR Queue Toggle", "CLOSE QUEUE", new Vector2(_panelWidth * 0.12f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), () => { _ = ToggleQueueOpen(); });
            _blocklistButton = CreateButton(root, "BSR Blocklist", "BLOCKLIST", new Vector2(_panelWidth * 0.36f, _panelHeight * 0.34f), new Vector2(_panelWidth * 0.205f, _panelHeight * 0.075f), ShowBlocklistTab);
            _previousPageButton = CreateButton(root, "BSR Previous Page", "PREVIOUS", new Vector2(-_panelWidth * 0.36f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.20f, _panelHeight * 0.075f), () => ChangePage(-1));
            _nextPageButton = CreateButton(root, "BSR Next Page", "NEXT", new Vector2(-_panelWidth * 0.145f, -_panelHeight * 0.34f), new Vector2(_panelWidth * 0.20f, _panelHeight * 0.075f), () => ChangePage(1));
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
            hint.color = new Color(0.34f, 0.112f, 1f, 1f);
            ApplyGrabHandleStyle();
            _lastPersistedPosition = _panel.ScreenPosition;
            _lastPersistedRotation = _panel.ScreenRotation;
            RelayoutPanel();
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
                if (image is ImageViewBase)
                {
                    // Custom BSR controls use plain Unity Images. HMUI ImageViewBase
                    // instances in this FloatingScreen are inherited prefab surfaces.
                    image.enabled = false;
                    image.raycastTarget = false;
                    continue;
                }
                    image.material = GetBsrUiMaterial();
                if (image.gameObject.name == "RiftPulse BSR Panel Surface" || image.gameObject.name == "RiftPulse BSR Detail Card") continue;
                // Preserve our button backgrounds; bake the dark shade into inherited prefab
                // surfaces too, instead of trusting that HMUI's material respects Image.color.
                if (image.gameObject.name.StartsWith("BSR ", StringComparison.Ordinal) &&
                    image.gameObject.name.EndsWith(" Background", StringComparison.Ordinal))
                    continue;
                image.sprite = GetSolidColorSprite(new Color(0.018f, 0.028f, 0.060f, 1f));
                image.color = Color.white;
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
            viewportRect.anchoredPosition = new Vector2(0f, -_panelHeight * 0.005f);
            viewportRect.sizeDelta = new Vector2(_panelWidth * 0.94f, _panelHeight * 0.53f);
            var viewportImage = viewportObject.GetComponent<Image>();
            viewportImage.sprite = GetSolidColorSprite(new Color(0.025f, 0.04f, 0.075f, 1f));
            viewportImage.type = Image.Type.Simple;
            viewportImage.material = GetBsrUiMaterial();
            viewportImage.color = Color.white;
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
            // PCVR keeps every active request in one scrollable list so no
            // request disappears behind a fixed row limit.
            _queueScroll.vertical = true;
            _queueScroll.movementType = ScrollRect.MovementType.Clamped;
            _queueScroll.scrollSensitivity = 20f;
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
            var font = RiftPulseModuleRegistry.Chat?.ResolvePanelFont();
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

        private float TextScale => Mathf.Clamp(1f / Mathf.Min(_panelWidth / 180f, _panelHeight / 112f), 1f, 1.5f);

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
            {
                panelBackground.sprite = GetSolidColorSprite(new Color(0.018f, 0.028f, 0.060f, 1f));
                panelBackground.material = GetBsrUiMaterial();
                panelBackground.color = Color.white;
                panelBackground.raycastTarget = false;
            }
            ApplyPanelBackgroundOpacity();
            if (_header != null)
            {
                var rect = _header.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(0f, _panelHeight * 0.5f - 5f);
                rect.sizeDelta = new Vector2(_panelWidth * 0.65f, 7f);
                _header.fontSize = 4.2f * TextScale;
            }
            SetButtonLayout(_backButton,
                new Vector2(_panelWidth * 0.42f, _panelHeight * 0.5f - 5f),
                new Vector2(_panelWidth * 0.13f, _panelHeight * 0.065f));
            if (_status != null)
            {
                var rect = _status.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(0f, -_panelHeight * 0.5f + 6.8f);
                rect.sizeDelta = new Vector2(_panelWidth - 14f, 2.8f);
                _status.fontSize = 1.65f * TextScale;
                _status.enableWordWrapping = false;
                _status.overflowMode = TextOverflowModes.Ellipsis;
            }

            // Full-width queue, with a compact toolbar above and actions below.
            if (_detailCardBackground != null) _detailCardBackground.gameObject.SetActive(false);
            if (_detailArtwork != null) _detailArtwork.gameObject.SetActive(false);
            if (_detail != null)
            {
                var rect = _detail.GetComponent<RectTransform>();
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(_panelWidth * 0.86f, _panelHeight * 0.22f);
                _detail.fontSize = 2.15f * TextScale;
                _detail.alignment = TextAlignmentOptions.Center;
            }
            if (_queueViewport != null)
            {
                _queueViewport.anchoredPosition = new Vector2(0f, -_panelHeight * 0.005f);
                _queueViewport.sizeDelta = new Vector2(_panelWidth * 0.94f, _panelHeight * 0.53f);
            }

            var toolbarY = _panelHeight * 0.35f;
            var toolbarSize = new Vector2(_panelWidth * 0.19f, _panelHeight * 0.075f);
            SetButtonLayout(_clearQueueButton, new Vector2(-_panelWidth * 0.36f, toolbarY), toolbarSize);
            SetButtonLayout(_historyTabButton, new Vector2(-_panelWidth * 0.12f, toolbarY), toolbarSize);
            SetButtonLayout(_queueToggleButton, new Vector2(_panelWidth * 0.12f, toolbarY), toolbarSize);
            SetButtonLayout(_blocklistButton, new Vector2(_panelWidth * 0.36f, toolbarY), toolbarSize);

            var actionY = -_panelHeight * 0.385f;
            var actionSize = new Vector2(_panelWidth * 0.225f, _panelHeight * 0.075f);
            SetButtonLayout(_yesButton, new Vector2(-_panelWidth * 0.375f, actionY), actionSize);
            SetButtonLayout(_noButton, new Vector2(-_panelWidth * 0.125f, actionY), actionSize);
            SetButtonLayout(_blockSelectedButton, new Vector2(_panelWidth * 0.125f, actionY), actionSize);
            SetButtonLayout(_refreshButton, new Vector2(_panelWidth * 0.375f, actionY), actionSize);
            if (_previousPageButton != null) _previousPageButton.gameObject.SetActive(false);
            if (_nextPageButton != null) _nextPageButton.gameObject.SetActive(false);
            ApplyGrabHandleStyle();

            foreach (var row in _rowButtons)
            {
                if (row == null) continue;
                var rowRect = row.GetComponent<RectTransform>();
                var element = row.GetComponent<LayoutElement>();
                var rowHeight = element != null && element.preferredHeight > 0f
                    ? element.preferredHeight : GetDifficultyRowHeight(string.Empty);
                rowRect.sizeDelta = new Vector2(_panelWidth * 0.94f, rowHeight);
                var cover = row.transform.Find("BSR Row Cover") as RectTransform;
                if (cover != null)
                {
                    cover.anchoredPosition = new Vector2(-_panelWidth * 0.405f, 0f);
                    cover.sizeDelta = new Vector2(15.5f, 15.5f);
                }
                var title = row.transform.Find("BSR Song Title")?.GetComponent<TextMeshProUGUI>();
                if (title != null)
                {
                    title.GetComponent<RectTransform>().anchoredPosition = new Vector2(-_panelWidth * 0.135f, 2.7f);
                    title.GetComponent<RectTransform>().sizeDelta = new Vector2(_panelWidth * 0.50f, 4f);
                    title.fontSize = 2.2f * TextScale;
                }
                var command = row.transform.Find("BSR Song Command")?.GetComponent<TextMeshProUGUI>();
                if (command != null)
                {
                    command.GetComponent<RectTransform>().anchoredPosition = new Vector2(-_panelWidth * 0.135f, -2.5f);
                    command.GetComponent<RectTransform>().sizeDelta = new Vector2(_panelWidth * 0.50f, 3.5f);
                    command.fontSize = 1.8f * TextScale;
                }
                var stats = row.transform.Find("BSR Song Difficulties")?.GetComponent<TextMeshProUGUI>();
                if (stats != null)
                {
                    stats.GetComponent<RectTransform>().anchoredPosition = new Vector2(_panelWidth * 0.315f, 0f);
                    stats.GetComponent<RectTransform>().sizeDelta = new Vector2(_panelWidth * 0.27f, Math.Max(2f, rowHeight - 2f));
                    stats.fontSize = 1.45f * TextScale;
                }
                if (element != null) element.preferredWidth = _panelWidth * 0.94f;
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
            return RiftPulseTextureFactory.GetSolidColorSprite(Color.white);
        }

        private static Sprite GetSolidColorSprite(Color color)
        {
            return RiftPulseTextureFactory.GetSolidColorSprite(color);
        }

        private static Material? GetBsrUiMaterial()
        {
            return RiftPulseTextureFactory.GetUiMaterial();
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
            var buttonColor = new Color(0.055f, 0.085f, 0.15f, 1f);
            backgroundImage.sprite = GetSolidColorSprite(buttonColor);
            backgroundImage.type = Image.Type.Simple;
            backgroundImage.color = Color.white;
            backgroundImage.material = GetBsrUiMaterial();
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
            image.sprite = GetSolidColorSprite(tint);
            image.type = Image.Type.Simple;
            image.color = Color.white;
            image.material = GetBsrUiMaterial();
            image.SetAllDirty();
        }

        private List<SongRequest> VisibleRequests => _showingBlocklist ? _blocklistRequests
            : _showingHistory ? _historyRequests : _requests;

        private void SelectRequest(int index)
        {
            var visible = VisibleRequests;
            if (index < 0 || index >= visible.Count) return;
            _selectedIndex = index;
            RenderQueue();
        }

        private void ShowQueueTab()
        {
            _showingHistory = false;
            _showingBlocklist = false;
            _clearConfirmation = false;
            _blockConfirmation = false;
            _selectedIndex = -1;
            RenderQueue();
        }

        private void ShowHistoryTab()
        {
            _showingHistory = true;
            _showingBlocklist = false;
            _clearConfirmation = false;
            _blockConfirmation = false;
            _selectedIndex = -1;
            RenderQueue();
        }

        private void ShowBlocklistTab()
        {
            _showingHistory = false;
            _showingBlocklist = true;
            _clearConfirmation = false;
            _blockConfirmation = false;
            _selectedIndex = -1;
            RenderQueue();
        }

        private void ChangePage(int delta)
        {
            // The queue now uses one scrollable list rather than fixed four-row pages.
            _selectedIndex = -1;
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
            _detailArtwork.sprite = GetSolidColorSprite(new Color(0.10f, 0.18f, 0.30f, 1f));
            _detailArtwork.color = Color.white;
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

                byte[]? bytes = null;
                try { bytes = await Http.GetByteArrayAsync(coverUri).ConfigureAwait(false); }
                catch (Exception exception) { Debug.LogWarning("[RiftPulse] Primary BeatSaver cover URL failed for " + item.Key + ": " + exception.Message); }
                // BeatSaver has migrated map artwork to cfcdn. Retry by map hash
                // even when the metadata URL exists but its host no longer serves it.
                if ((bytes == null || bytes.Length < 128) && hashMatch.Success)
                {
                    try
                    {
                        var fallbackUrl = "https://cfcdn.beatsaver.com/" + hashMatch.Groups[1].Value + ".jpg";
                        bytes = await Http.GetByteArrayAsync(fallbackUrl).ConfigureAwait(false);
                    }
                    catch (Exception exception) { Debug.LogWarning("[RiftPulse] BeatSaver cfcdn cover fallback failed for " + item.Key + ": " + exception.Message); }
                }
                if (bytes == null || bytes.Length < 128 || bytes.Length > 4 * 1024 * 1024) return;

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
            // The full-width request queue owns the canvas; legacy details stay hidden.
            if (_detailCardBackground != null) _detailCardBackground.gameObject.SetActive(false);
            if (_detailArtwork != null) _detailArtwork.gameObject.SetActive(false);
            if (_detail != null) _detail.gameObject.SetActive(false);
        }

        private void ShowQueueNotice(string message)
        {
            SetDetailPaneVisible(true);
            if (_detail == null) return;
            var rect = _detail.GetComponent<RectTransform>();
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(_panelWidth * 0.86f, _panelHeight * 0.22f);
            _detail.alignment = TextAlignmentOptions.Center;
            _detail.fontSize = 2.15f * TextScale;
            _detail.text = message;
            _detail.transform.SetAsLastSibling();
            _detail.gameObject.SetActive(true);
        }

        private void HideQueueNotice()
        {
            SetDetailPaneVisible(false);
            if (_detail != null) _detail.gameObject.SetActive(false);
        }

        private void RenderQueue()
        {
            foreach (var button in _rowButtons)
                if (button != null) Destroy(button.gameObject);
            _rowButtons.Clear();

            var visible = VisibleRequests;
            var start = 0;
            var end = visible.Count;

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

            if (!_clearConfirmation && !_blockConfirmation)
            {
                for (var i = start; i < end; i++)
                {
                    var item = visible[i];
                    var song = string.IsNullOrWhiteSpace(item.Song)
                        ? (string.IsNullOrWhiteSpace(item.Key) ? "Invalid song request" : "BeatSaver " + item.Key)
                        : item.Song;
                    if (song.Length > 64) song = song.Substring(0, 61) + "...";
                    var stateLabel = _showingBlocklist ? "  /  BLOCKED" : _showingHistory
                        ? (item.Status == "downloaded" ? "  /  DOWNLOADED"
                            : item.Status == "played" ? "  /  PLAYED"
                            : item.Status == "rejected" ? "  /  " + (string.IsNullOrEmpty(item.ResultCode) ? "REJECTED" : item.ResultCode.Replace("_", " ").ToUpperInvariant())
                            : item.Status == "failed" ? "  /  " + (string.IsNullOrEmpty(item.ResultCode) ? "FAILED" : item.ResultCode.Replace("_", " ").ToUpperInvariant()) : "  /  " + item.Status.ToUpperInvariant())
                        : (item.Status == "playing" ? "  /  READY" : "");
                    var rowIndex = i;
                    var selected = i == _selectedIndex;
                    var button = CreateSongCard(_queueContent!, item, song, stateLabel, i, selected,
                        () => SelectRequest(rowIndex));
                    var layout = button.GetComponent<LayoutElement>();
                    if (layout == null) layout = button.gameObject.AddComponent<LayoutElement>();
                    var rowHeight = GetDifficultyRowHeight(item.Key);
                    layout.preferredWidth = _panelWidth * 0.94f;
                    layout.preferredHeight = rowHeight;
                    layout.flexibleWidth = 0f;
                    layout.flexibleHeight = 0f;
                    button.interactable = true;
                    if (i < 20 && !string.IsNullOrWhiteSpace(item.Key))
                        _ = EnsureMapMetadata(item.Key);
                    _rowButtons.Add(button);
                }
            }

            if (_clearConfirmation || _blockConfirmation)
            {
                ShowQueueNotice(_clearConfirmation
                    ? "ARE YOU SURE YOU WANT TO CLEAR THE ENTIRE QUEUE?\n\nThis removes every active song request from your account."
                    : "ARE YOU SURE YOU WANT TO BLOCK THIS SONG?\n\nIt will be removed from the queue and future requests will be rejected.");
                SetButtonLabel(_yesButton, _clearConfirmation ? "YES, CLEAR" : "YES, BLOCK");
                SetButtonLabel(_noButton, "NO, CANCEL");
                SetActionButtons(!_actionInProgress);
                if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(false); _blockSelectedButton.interactable = false; }
                if (_refreshButton != null) { _refreshButton.gameObject.SetActive(false); _refreshButton.interactable = false; }
            }
            else if (visible.Count == 0)
            {
                ShowQueueNotice(_showingBlocklist
                    ? "BLOCKLIST EMPTY\n\nSongs you block from the request queue will appear here."
                    : _showingHistory
                        ? "NO RECENT SONGS YET\n\nYour latest 15 request results will appear here."
                        : "NO REQUESTS YET\n\nViewer requests from Twitch, YouTube, and TikTok will appear here.");
                SetActionButtons(false);
                if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(false); _blockSelectedButton.interactable = false; }
                if (_refreshButton != null) { _refreshButton.gameObject.SetActive(true); _refreshButton.interactable = !_actionInProgress; }
                if (_status != null && !_actionInProgress)
                    _status.text = _showingBlocklist ? "No blocked songs." :
                        _showingHistory ? "No recent songs." : !_queueOpen ? "QUEUE CLOSED  /  OPEN QUEUE TO ACCEPT REQUESTS" : "QUEUE OPEN  /  Waiting for viewer requests";
            }
            else if (_selectedIndex < 0 || _selectedIndex >= visible.Count)
            {
                HideQueueNotice();
                SetActionButtons(false);
                if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(false); _blockSelectedButton.interactable = false; }
                if (_refreshButton != null) { _refreshButton.gameObject.SetActive(true); _refreshButton.interactable = !_actionInProgress; }
                if (_status != null && !_actionInProgress)
                    _status.text = "Select a song to approve, remove, or block it.";
            }
            else
            {
                HideQueueNotice();
                var selectedRequest = visible[_selectedIndex];
                if (_showingBlocklist)
                {
                    SetActionButtons(!_actionInProgress);
                    SetButtonLabel(_yesButton, "YES, UNBLOCK");
                    SetButtonLabel(_noButton, "NO, BACK");
                    if (_yesButton != null) _yesButton.interactable = !_actionInProgress;
                    if (_noButton != null) _noButton.interactable = !_actionInProgress;
                    if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(false); _blockSelectedButton.interactable = false; }
                }
                else
                {
                    SetButtonLabel(_yesButton, selectedRequest.Status == "playing" ? "READY" : "YES / DOWNLOAD");
                    SetButtonLabel(_noButton, "NO / REMOVE");
                    SetActionButtons(!_showingHistory && !_actionInProgress && selectedRequest.Status != "playing");
                    var showBlock = !_showingHistory && !_actionInProgress && selectedRequest.Status != "playing";
                    if (_blockSelectedButton != null) { _blockSelectedButton.gameObject.SetActive(showBlock); _blockSelectedButton.interactable = showBlock; }
                }
                if (_refreshButton != null) { _refreshButton.gameObject.SetActive(true); _refreshButton.interactable = !_actionInProgress; }
                if (_status != null && !_actionInProgress)
                    _status.text = "SELECTED: " + Escape(selectedRequest.Requester, 18) + "  /  " +
                        Escape(selectedRequest.Song, 42) + "  /  " + (_showingHistory ? "HISTORY" : _showingBlocklist ? "BLOCKED" : selectedRequest.Status.ToUpperInvariant());
            }

            if (_previousPageButton != null) _previousPageButton.gameObject.SetActive(false);
            if (_nextPageButton != null) _nextPageButton.gameObject.SetActive(false);
            if (_queueContent != null)
            {
                _queueContent.ForceUpdateRectTransforms();
                LayoutRebuilder.ForceRebuildLayoutImmediate(_queueContent);
            }
            if (_queueScroll != null)
            {
                _queueScroll.vertical = true;
                if (_scrollToNewestAfterRender)
                {
                    _queueScroll.verticalNormalizedPosition = 0f;
                    _scrollToNewestAfterRender = false;
                }
            }

            if (_panel != null)
                RiftPulseTextureFactory.ApplyUiMaterialToSubtree(_panel.transform);
        }

        private static string DifficultyLabel(string value)
        {
            var safeValue = value ?? "";
            switch (safeValue.Replace(" ", "").ToLowerInvariant())
            {
                case "easy": return "EASY";
                case "normal": return "N";
                case "hard": return "H";
                case "expert": return "E";
                case "expertplus": return "E+";
                default: return safeValue.Length > 5 ? safeValue.Substring(0, 5).ToUpperInvariant() : safeValue.ToUpperInvariant();
            }
        }

        private static MapDifficultyInfo BuildDifficultyInfo(JObject diff)
        {
            var difficulty = diff.Value<string>("difficulty") ?? "";
            var characteristic = diff.Value<string>("characteristic") ?? "";
            var npsValue = diff.Value<double?>("nps");
            var rank = difficulty.Equals("Easy", StringComparison.OrdinalIgnoreCase) ? 1
                : difficulty.Equals("Normal", StringComparison.OrdinalIgnoreCase) ? 2
                : difficulty.Equals("Hard", StringComparison.OrdinalIgnoreCase) ? 3
                : difficulty.Equals("Expert", StringComparison.OrdinalIgnoreCase) ? 4
                : difficulty.Equals("ExpertPlus", StringComparison.OrdinalIgnoreCase) ? 5 : 0;
            var color = rank == 1 ? "49D17D" : rank == 2 ? "4F9FFF"
                : rank == 3 ? "F3D64E" : rank == 4 ? "FF8738"
                : rank == 5 ? "B34DFF" : "DCE7FF";
            return new MapDifficultyInfo
            {
                Label = DifficultyLabel(difficulty),
                Nps = npsValue.HasValue && npsValue.Value >= 0
                    ? npsValue.Value.ToString("0.00", CultureInfo.InvariantCulture) : "",
                Color = color,
                Rank = rank,
                Characteristic = characteristic
            };
        }

        private float GetDifficultyRowHeight(string key)
        {
            // Reserve enough room for the usual five Standard difficulties even
            // while BeatSaver metadata is still loading. Add height for maps with
            // alternate characteristics so no difficulty is clipped.
            var count = _mapMetadata.TryGetValue(key ?? string.Empty, out var metadata)
                ? Math.Max(1, metadata.Difficulties.Count) : 5;
            return Mathf.Max(_panelHeight * 0.155f, 6.5f + count * 3.0f);
        }


        private string BuildDifficultyMarkup(string key)
        {
            if (!_mapMetadata.TryGetValue(key, out var metadata))
                return "<color=#A7B7D1>LOADING MAP INFO</color>";
            if (metadata.Failed || metadata.Difficulties.Count == 0)
                return "<color=#A7B7D1>NPS / DIFF UNAVAILABLE</color>";

            return string.Join("\n", metadata.Difficulties
                .OrderBy(value => value.Rank)
                .ThenBy(value => value.Characteristic, StringComparer.OrdinalIgnoreCase)
                .Select(value =>
                {
                    var characteristic = string.IsNullOrWhiteSpace(value.Characteristic) ||
                        value.Characteristic.Equals("Standard", StringComparison.OrdinalIgnoreCase)
                        ? "" : "  " + value.Characteristic;
                    return "<color=#" + value.Color + ">" +
                        (string.IsNullOrEmpty(value.Nps) ? "--" : value.Nps) + " NPS\n" +
                        value.Label + characteristic + "</color>";
                }));
        }

        private Button CreateSongCard(RectTransform parent, SongRequest item, string song,
            string stateLabel, int index, bool selected, Action onClick)
        {
            var rowWidth = _panelWidth * 0.94f;
            var rowHeight = GetDifficultyRowHeight(item.Key);
            var button = CreateButton(parent, "BSR Song Row " + index, "", Vector2.zero,
                new Vector2(rowWidth, rowHeight), onClick);
            var rowRect = button.GetComponent<RectTransform>();
            var background = button.targetGraphic as Image;
            if (background != null)
            {
                SetButtonTint(button, new Color(0.012f, 0.020f, 0.040f, 1f));
                if (selected)
                {
                    var borderObject = new GameObject("BSR Selected Blue Outline",
                        typeof(RectTransform), typeof(Image));
                    var borderRect = borderObject.GetComponent<RectTransform>();
                    borderRect.SetParent(rowRect, false);
                    borderRect.anchorMin = Vector2.zero;
                    borderRect.anchorMax = Vector2.one;
                    borderRect.offsetMin = Vector2.zero;
                    borderRect.offsetMax = Vector2.zero;
                    borderRect.SetAsFirstSibling();
                    var borderImage = borderObject.GetComponent<Image>();
                    borderImage.sprite = GetSolidColorSprite(new Color(0.12f, 0.43f, 1f, 1f));
                    borderImage.color = Color.white;
                    borderImage.material = GetBsrUiMaterial();
                    borderImage.raycastTarget = false;
                    background.rectTransform.offsetMin = new Vector2(0.55f, 0.55f);
                    background.rectTransform.offsetMax = new Vector2(-0.55f, -0.55f);
                    SetButtonTint(button, new Color(0.018f, 0.035f, 0.075f, 1f));
                }
            }

            var coverObject = new GameObject("BSR Row Cover", typeof(RectTransform), typeof(Image));
            var coverRect = coverObject.GetComponent<RectTransform>();
            coverRect.SetParent(rowRect, false);
            // Anchor from the row center because the cover offset is negative X.
            // Left-edge anchoring placed the image outside the row, making covers invisible.
            coverRect.anchorMin = coverRect.anchorMax = new Vector2(0.5f, 0.5f);
            coverRect.pivot = new Vector2(0.5f, 0.5f);
            coverRect.anchoredPosition = new Vector2(-_panelWidth * 0.395f, 0f);
            coverRect.sizeDelta = new Vector2(18f, 18f);
            var coverImage = coverObject.GetComponent<Image>();
            coverImage.sprite = _mapMetadata.TryGetValue(item.Key, out var map) && map.CoverSprite != null
                ? map.CoverSprite : GetSolidColorSprite(new Color(0.10f, 0.15f, 0.23f, 1f));
            coverImage.color = Color.white;
            RiftPulseTextureFactory.ApplyUiMaterial(coverImage);
            coverImage.enabled = true;
            coverImage.SetAllDirty();
            coverImage.preserveAspect = true;
            coverImage.raycastTarget = false;

            var title = CreateText(rowRect, song,
                new Vector2(-_panelWidth * 0.075f, 2.7f),
                new Vector2(_panelWidth * 0.43f, 4.5f), 3.0f, TextAlignmentOptions.Left);
            title.gameObject.name = "BSR Song Title";
            title.enableWordWrapping = false;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.raycastTarget = false;

            var commandText = "!bsr " + (string.IsNullOrWhiteSpace(item.Key) ? "unavailable" : item.Key) +
                (string.IsNullOrEmpty(stateLabel) ? "" : stateLabel);
            var command = CreateText(rowRect, commandText,
                new Vector2(-_panelWidth * 0.075f, -2.5f),
                new Vector2(_panelWidth * 0.43f, 3.8f), 2.35f, TextAlignmentOptions.Left);
            command.gameObject.name = "BSR Song Command";
            command.enableWordWrapping = false;
            command.overflowMode = TextOverflowModes.Ellipsis;
            command.color = new Color(0.82f, 0.87f, 0.96f, 1f);
            command.raycastTarget = false;

            var stats = CreateText(rowRect, BuildDifficultyMarkup(item.Key),
                new Vector2(_panelWidth * 0.32f, 0f),
                new Vector2(_panelWidth * 0.28f, Mathf.Max(2f, rowHeight - 2f)),
                1.8f, TextAlignmentOptions.Right);
            stats.gameObject.name = "BSR Song Difficulties";
            stats.enableWordWrapping = false;
            stats.enableAutoSizing = true;
            stats.fontSizeMin = 1.2f * TextScale;
            stats.fontSizeMax = 1.8f * TextScale;
            stats.alignment = TextAlignmentOptions.Right;
            stats.overflowMode = TextOverflowModes.Ellipsis;
            stats.raycastTarget = false;
            return button;
        }

        private async Task EnsureMapMetadata(string key)
        {
            if (string.IsNullOrWhiteSpace(key) ||
                !Regex.IsMatch(key, "^[a-fA-F0-9]{5,8}$") ||
                _mapMetadata.ContainsKey(key) || _mapMetadataLoading.Count >= 4 || !_mapMetadataLoading.Add(key))
                return;

            try
            {
                var payload = await Http.GetStringAsync(
                    "https://api.beatsaver.com/maps/id/" + Uri.EscapeDataString(key)).ConfigureAwait(false);
                var root = JObject.Parse(payload);
                var version = (root["versions"] as JArray)?.OfType<JObject>().FirstOrDefault();
                var metadata = new MapMetadataInfo();
                var diffs = version?["diffs"] as JArray;
                if (diffs != null)
                {
                    foreach (var diff in diffs.OfType<JObject>())
                    {
                        var info = BuildDifficultyInfo(diff);
                        if (!string.IsNullOrEmpty(info.Label)) metadata.Difficulties.Add(info);
                    }
                }

                // Keep every difficulty BeatSaver returns, including alternate characteristics.

                var coverUrl = version?.Value<string>("coverURL") ?? root.Value<string>("coverURL") ?? "";
                var hash = version?.Value<string>("hash") ?? root.Value<string>("hash") ?? "";
                Uri? coverUri = null;
                if (Uri.TryCreate(coverUrl, UriKind.Absolute, out var parsed) &&
                    parsed.Scheme == Uri.UriSchemeHttps &&
                    (parsed.Host.Equals("beatsaver.com", StringComparison.OrdinalIgnoreCase) ||
                     parsed.Host.EndsWith(".beatsaver.com", StringComparison.OrdinalIgnoreCase)))
                    coverUri = parsed;
                if (Regex.IsMatch(hash, "^[a-fA-F0-9]{40}$"))
                    coverUri = new Uri("https://cfcdn.beatsaver.com/" + hash + ".jpg");

                if (coverUri == null)
                    Debug.LogWarning("[RiftPulse] BeatSaver did not provide a usable cover URL or map hash for " + key + ".");
                byte[]? coverBytes = null;
                if (coverUri != null)
                {
                    byte[] bytes;
                    try { bytes = await Http.GetByteArrayAsync(coverUri).ConfigureAwait(false); }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("[RiftPulse] Primary BeatSaver cover URL failed for " + key + ": " + exception.Message);
                        bytes = Array.Empty<byte>();
                    }
                    if (bytes.Length >= 128 && bytes.Length <= 4 * 1024 * 1024)
                    {
                        coverBytes = bytes;
                        Debug.Log("[RiftPulse] BeatSaver cover downloaded for " + key + " (" + bytes.Length + " bytes from " + coverUri.Host + ").");
                    }
                    else Debug.LogWarning("[RiftPulse] BeatSaver cover response was not a usable image for " + key + " (" + bytes.Length + " bytes).");
                }

                MainThread(() =>
                {
                    try
                    {
                        if (coverBytes != null)
                        {
                            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                            if (texture.LoadImage(coverBytes))
                            {
                                texture.wrapMode = TextureWrapMode.Clamp;
                                texture.filterMode = FilterMode.Bilinear;
                                metadata.CoverTexture = texture;
                                metadata.CoverSprite = Sprite.Create(texture,
                                    new Rect(0f, 0f, texture.width, texture.height),
                                    new Vector2(0.5f, 0.5f));
                                Debug.Log("[RiftPulse] BeatSaver cover decoded for " + key +
                                    " (" + texture.width + "x" + texture.height + ").");
                            }
                            else Destroy(texture);
                        }
                        _mapMetadata[key] = metadata;
                        _mapMetadataLoading.Remove(key);
                        if (_panelOpenRequested && _panel != null) RenderQueue();
                    }
                    catch (Exception exception)
                    {
                        _mapMetadataLoading.Remove(key);
                        Debug.LogWarning("[RiftPulse] Could not render BSR map metadata for " + key + ": " + exception.Message);
                    }
                });
            }
            catch (Exception exception)
            {
                MainThread(() =>
                {
                    _mapMetadata[key] = new MapMetadataInfo { Failed = true };
                    _mapMetadataLoading.Remove(key);
                    Debug.LogWarning("[RiftPulse] Could not load BeatSaver metadata for " + key + ": " + exception.Message);
                    if (_panelOpenRequested && _panel != null) RenderQueue();
                });
            }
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

        private static List<SongRequest> ParseRequestItems(JToken? token, bool blocklist, int limit)
        {
            var result = new List<SongRequest>();
            if (!(token is JArray items)) return result;
            foreach (var entry in items.OfType<JObject>().Take(limit))
            {
                var item = new SongRequest
                {
                    Id = entry.Value<string>("id") ?? "",
                    Key = entry.Value<string>("beatsaverKey") ?? "",
                    Song = entry.Value<string>("songName") ?? "",
                    Requester = entry.Value<string>("requesterName") ?? "",
                    Provider = entry.Value<string>("provider") ?? "",
                    Status = blocklist ? "blocked" : entry.Value<string>("status") ?? "",
                    ResultCode = entry.Value<string>("resultCode") ?? ""
                };
                if (blocklist ? !string.IsNullOrWhiteSpace(item.Key) : !string.IsNullOrWhiteSpace(item.Id))
                    result.Add(item);
            }
            return result;
        }

        private async Task RefreshQueue()
        {
            if (_polling) return;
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
                        // Queue snapshots are polled periodically. Avoid rebuilding
                        // the complete request/detail UI when the server returned the
                        // exact same snapshot as the previous poll.
                        if (string.Equals(_lastQueuePayload, payload, StringComparison.Ordinal))
                        {
                            _lastQueueError = "";
                            return;
                        }
                        _lastQueuePayload = payload;
                        // Parse the API contract as JSON rather than scanning for property names.
                        // The queueOpen setting is nested under "settings", not at the response root.
                        var root = JObject.Parse(payload);
                        var moduleEnabled = root.Value<bool?>("enabled") ?? true;
                        var queueOpen = root["settings"]?.Value<bool?>("queueOpen") ?? true;
                        var next = ParseRequestItems(root["requests"], false, 500);
                        var history = ParseRequestItems(root["history"], false, 50);
                        var blocklist = ParseRequestItems(root["blocklist"], true, 500);
                        MainThread(() =>
                        {
                            _moduleEnabled = moduleEnabled;
                            if (_panel != null && _panel.gameObject != null)
                                _panel.gameObject.SetActive(moduleEnabled);
                        });

                        if (_lastLoggedQueueCount != next.Count || _lastLoggedModuleEnabled != moduleEnabled)
                        {
                            Debug.Log("[RiftPulse] BSR queue sync: enabled=" + moduleEnabled +
                                ", active=" + next.Count + ", history=" + history.Count);
                            _lastLoggedQueueCount = next.Count;
                            _lastLoggedModuleEnabled = moduleEnabled;
                        }
                        _lastQueueError = "";
                        var activeBeforeRefresh = _showingBlocklist ? _blocklistRequests
                            : _showingHistory ? _historyRequests : _requests;
                        var selectedId = _selectedIndex >= 0 && _selectedIndex < activeBeforeRefresh.Count
                            ? activeBeforeRefresh[_selectedIndex].Id : "";
                        MainThread(() =>
                        {
                            var hasNewRequest = next.Any(item => !_requests.Any(existing => existing.Id == item.Id));
                            _scrollToNewestAfterRender = hasNewRequest &&
                                !_showingHistory && !_showingBlocklist && string.IsNullOrEmpty(selectedId);
                            _requests.Clear();
                            _requests.AddRange(next);
                            _historyRequests.Clear();
                            _historyRequests.AddRange(history);
                            _blocklistRequests.Clear();
                            _blocklistRequests.AddRange(blocklist);
                            _queueOpen = queueOpen;
                            var visible = VisibleRequests;
                            _selectedIndex = string.IsNullOrEmpty(selectedId) ? -1 : visible.FindIndex(item => item.Id == selectedId);
                            if (_panelOpenRequested && _panel != null && _panel.gameObject != null)
                                RenderQueue();
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                var message = ex.Message;
                if (!string.Equals(_lastQueueError, message, StringComparison.Ordinal))
                {
                    Debug.LogWarning("[RiftPulse] BSR queue refresh failed: " + message);
                    _lastQueueError = message;
                }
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
            var completionMessage = "";
            MainThread(() => { SetActionButtons(false); if (_status != null) _status.text = "Starting download for " + item.Song + "..."; });
            try
            {
                await DownloadAndInstall(item).ConfigureAwait(false);
                await UpdateRequestStatus(item.Id, "downloaded").ConfigureAwait(false);
                completionMessage = "Installed " + item.Song + ". The song is in Custom Levels; RiftPulse is staying open.";
                MainThread(() =>
                {
                    _requests.RemoveAll(value => value.Id == item.Id);
                    _selectedIndex = -1;
                    RenderQueue();
                });
            }
            catch (Exception ex)
            {
                completionMessage = "Download failed: " + ex.Message;
                Debug.LogWarning("[RiftPulse] " + completionMessage);
            }
            finally
            {
                _actionInProgress = false;
                MainThread(() =>
                {
                    RenderQueue();
                    // RenderQueue normally writes the queue count into the footer.
                    // Preserve the actual download result so a timeout/failure is visible.
                    if (_status != null && !string.IsNullOrEmpty(completionMessage))
                        _status.text = completionMessage;
                });
            }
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

            // Application.dataPath is a Unity API. Capture it synchronously from
            // the button's main-thread callback before the first ConfigureAwait(false)
            // continuation moves this method onto a worker thread.
            var gameDataPath = Application.dataPath;
            if (string.IsNullOrWhiteSpace(gameDataPath) || !Directory.Exists(gameDataPath))
                throw new InvalidOperationException("Beat Saber did not provide a valid game data directory. Restart the game and retry the request.");
            Debug.Log("[RiftPulse] BSR install target captured on Unity main thread: " + gameDataPath);

            MainThread(() => { if (_status != null) _status.text = "Checking BeatSaver map details..."; });
            Debug.Log("[RiftPulse] BSR download started: " + item.Key + " / " + item.Song);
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
            var customLevels = Path.Combine(gameDataPath, "CustomLevels");
            Directory.CreateDirectory(customLevels);

            // SongCore indexes custom levels by their content hash, not the short BeatSaver map ID.
            // If that hash is already present, refresh and open it instead of extracting a duplicate.
            // RiftPulse stores PCVR maps under the BeatSaver key folder name;
            // SongCore's SHA-1 hash is stored in the archive metadata, not the folder prefix.
            var existingSongDirectory = Directory.GetDirectories(customLevels, item.Key + "*")
                .FirstOrDefault(HasUsableSongFolder);
            // Keep an earlier extraction when SongCore has not indexed it yet.
            // A retry should refresh the existing files, not delete and redownload
            // the same archive every time the user presses Download.

            var downloadUrl = ReadJsonString(urlMatch.Groups[1].Value);
            if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !(uri.Host.Equals("cdn.beatsaver.com", StringComparison.OrdinalIgnoreCase) ||
                  uri.Host.EndsWith(".beatsaver.com", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("BeatSaver returned an untrusted download host.");

            MainThread(() => { if (_status != null) _status.text = "Downloading map archive (up to 100 MB)..."; });
            Debug.Log("[RiftPulse] BSR archive download started: " + item.Key + " from " + uri.Host);
            var bytes = await DownloadHttp.GetByteArrayAsync(uri).ConfigureAwait(false);
            Debug.Log("[RiftPulse] BSR archive received: " + item.Key + ", " + bytes.LongLength + " bytes");
            if (bytes.LongLength < 100 || bytes.LongLength > MaxDownloadBytes) throw new InvalidOperationException("The map archive has an unexpected size.");
            var safeName = Regex.Replace(item.Song ?? "BeatSaver Map", "[^a-zA-Z0-9 _-]", "").Trim();
            if (safeName.Length > 42) safeName = safeName.Substring(0, 42);
            if (safeName.Length == 0) safeName = "BeatSaver Map";
            var destination = !string.IsNullOrEmpty(existingSongDirectory)
                ? existingSongDirectory
                : Path.Combine(customLevels, item.Key + " (" + safeName + ")");
            var needsExtraction = !Directory.Exists(destination) || !HasUsableSongFolder(destination);
            if (needsExtraction)
            {
                if (Directory.Exists(destination))
                {
                    Debug.LogWarning("[RiftPulse] Replacing incomplete BSR extraction: " + destination);
                    Directory.Delete(destination, true);
                }

                // Extract to a clean staging directory first. BeatSaver archives can
                // contain a wrapper folder; the actual map root is the directory
                // containing Info.dat, not necessarily the archive root.
                var staging = Path.Combine(Path.GetTempPath(), "RiftPulse-BSR-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(staging);
                    MainThread(() => { if (_status != null) _status.text = "Extracting " + item.Song + "..."; });
                    var stagingRoot = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
                    using (var memory = new MemoryStream(bytes, false))
                    using (var archive = new ZipArchive(memory, ZipArchiveMode.Read, false))
                    {
                        long expandedBytes = 0;
                        foreach (var entry in archive.Entries)
                        {
                            var relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                            if (Path.IsPathRooted(relative) ||
                                relative.Split(Path.DirectorySeparatorChar).Any(part => part == ".." || part == "."))
                                throw new InvalidDataException("The BeatSaver archive contains an unsafe file path.");
                            expandedBytes += entry.Length;
                            if (expandedBytes > MaxExpandedBytes)
                                throw new InvalidDataException("The extracted song exceeds the 700 MB safety limit.");
                            var target = Path.GetFullPath(Path.Combine(staging, relative));
                            if (!target.StartsWith(stagingRoot, StringComparison.OrdinalIgnoreCase))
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

                    var infoPath = FindSongInfoFile(staging);
                    if (string.IsNullOrEmpty(infoPath))
                        throw new InvalidDataException("BeatSaver's archive did not contain Info.dat. Archive entries: " +
                            string.Join(", ", Directory.GetFiles(staging, "*", SearchOption.AllDirectories).Select(path => Path.GetFileName(path)).Take(12)));
                    var songRoot = Path.GetDirectoryName(infoPath)!;
                    var info = JObject.Parse(File.ReadAllText(infoPath));
                    var audioName = info.Value<string>("_songFilename")
                        ?? info["audio"]?.Value<string>("songFilename")
                        ?? info["audio"]?["songFilename"]?.Value<string>()
                        ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(audioName))
                        throw new InvalidDataException("Info.dat is missing its song audio filename.");
                    var audioRelative = audioName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                    if (Path.IsPathRooted(audioRelative) ||
                        audioRelative.Split(Path.DirectorySeparatorChar).Any(part => part == ".." || part == "."))
                        throw new InvalidDataException("Info.dat contains an unsafe audio path: " + audioName);
                    var stagedAudio = Path.GetFullPath(Path.Combine(songRoot, audioRelative));
                    var songRootPrefix = Path.GetFullPath(songRoot) + Path.DirectorySeparatorChar;
                    if (!stagedAudio.StartsWith(songRootPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(stagedAudio))
                        throw new InvalidDataException("Info.dat references an audio file that is missing from the archive: " + audioName);

                    // Copy the entire map-root tree, preserving subfolders referenced
                    // by Info.dat, and normalize the metadata filename for SongCore.
                    Directory.CreateDirectory(destination);
                    foreach (var file in Directory.GetFiles(songRoot, "*", SearchOption.AllDirectories))
                    {
                        var relative = file.Substring(songRoot.Length).TrimStart(Path.DirectorySeparatorChar);
                        var target = Path.Combine(destination, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(file, target, true);
                    }
                    var copiedInfo = Path.Combine(destination, "Info.dat");
                    if (!File.Exists(copiedInfo))
                    {
                        var copiedInfoSource = FindSongInfoFile(destination);
                        if (string.IsNullOrEmpty(copiedInfoSource))
                            throw new InvalidDataException("Info.dat could not be placed at the root of the installed map folder.");
                        File.Copy(copiedInfoSource, copiedInfo, true);
                    }
                }
                catch
                {
                    try { if (Directory.Exists(destination)) Directory.Delete(destination, true); } catch { }
                    throw;
                }
                finally
                {
                    try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                }
            }

            // SongCore scans immediate CustomLevels children. Validate the final
            // installed layout after staging has been copied, including the exact
            // audio path referenced by Info.dat.
            if (!HasUsableSongFolder(destination))
                throw new InvalidDataException("The map was extracted, but its root Info.dat or referenced audio file is missing from " + destination +
                    ". Check the RiftPulse log for the archive's Info.dat/audio validation details.");

            var installedInfoPath = FindSongInfoFile(destination);
            var installedInfo = JObject.Parse(File.ReadAllText(installedInfoPath!));
            var installedAudio = installedInfo.Value<string>("_songFilename")
                ?? installedInfo["audio"]?.Value<string>("songFilename")
                ?? installedInfo["audio"]?["songFilename"]?.Value<string>();
            Debug.Log("[RiftPulse] BSR extraction verified: folder=" + destination +
                ", topLevelFiles=" + Directory.GetFiles(destination, "*", SearchOption.TopDirectoryOnly).Length +
                ", audio=" + installedAudio);

            // SongCore's loader and Unity scene APIs are touched only on Beat
            // Saber's main thread. Wait for an existing scan to finish, request
            // one incremental scan, then poll its public load-state properties.
            // This avoids relying on a reflected event delegate that can fail to
            // complete even though SongCore has finished its scan.
            MainThread(() => { if (_status != null) _status.text = "Waiting for SongCore to index the downloaded map..."; });
            var indexed = await RefreshSongCoreAndWait(mapHash).ConfigureAwait(false);
            if (!indexed)
                throw new InvalidDataException(
                    "The map archive was extracted, but SongCore did not load its beatmap within 45 seconds. The files remain in CustomLevels and the request is still queued. Check that the map contains a valid Info.dat and audio file, then retry.");
            Debug.Log("[RiftPulse] BSR map indexed by SongCore: " + item.Key + " / " + mapHash);

            MainThread(() => BeginAutoOpenDownloadedSong(item, mapHash));
        }

        private static string? FindSongInfoFile(string directory)
        {
            try
            {
                if (!Directory.Exists(directory)) return null;
                return Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                    .Where(path => string.Equals(Path.GetFileName(path), "Info.dat", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(path => path.Length)
                    .FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        private static bool HasUsableSongFolder(string directory)
        {
            try
            {
                // SongCore scans only immediate CustomLevels children, so an
                // Info.dat buried in a wrapper folder is not an installed map.
                var infoPath = Directory.Exists(directory)
                    ? Directory.GetFiles(directory, "*", SearchOption.TopDirectoryOnly)
                        .FirstOrDefault(path => string.Equals(Path.GetFileName(path), "Info.dat", StringComparison.OrdinalIgnoreCase))
                    : null;
                if (string.IsNullOrEmpty(infoPath)) return false;

                var info = JObject.Parse(File.ReadAllText(infoPath));
                var audioName = info.Value<string>("_songFilename")
                    ?? info["audio"]?.Value<string>("songFilename")
                    ?? info["audio"]?["songFilename"]?.Value<string>()
                    ?? string.Empty;
                if (string.IsNullOrWhiteSpace(audioName)) return false;

                var audioRelative = audioName.Replace('/', Path.DirectorySeparatorChar)
                    .Replace('\\', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(audioRelative) ||
                    audioRelative.Split(Path.DirectorySeparatorChar).Any(part => part == ".." || part == "."))
                    return false;

                var songRoot = Path.GetDirectoryName(infoPath)!;
                var root = Path.GetFullPath(songRoot) + Path.DirectorySeparatorChar;
                var audioPath = Path.GetFullPath(Path.Combine(songRoot, audioRelative));
                if (!audioPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
                return File.Exists(audioPath) && new FileInfo(audioPath).Length > 0;
            }
            catch
            {
                return false;
            }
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

        private static async Task<bool> RefreshSongCoreAndWait(string mapHash)
        {
            var refreshRequested = false;
            var completedScanWithoutMap = false;
            var initial = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            if (!MainThread(() =>
            {
                try
                {
                    var loader = GetSongCoreLoaderType();
                    if (loader == null)
                        throw new InvalidOperationException("SongCore is not loaded. Install or enable SongCore, then retry the request.");

                    if (IsSongCoreMapInstalled(mapHash))
                    {
                        initial.TrySetResult(true);
                        return;
                    }

                    var sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? string.Empty;
                    if (string.Equals(sceneName, "GameCore", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The map is extracted correctly. Return to the Beat Saber main menu, then retry Download so SongCore can index it.");

                    var instance = GetSongCoreLoaderInstance(loader);
                    if (instance == null)
                        throw new InvalidOperationException("SongCore's Loader instance is not initialized yet.");

                    const BindingFlags staticFlags = BindingFlags.Public | BindingFlags.Static;
                    var loading = loader.GetProperty("AreSongsLoading", staticFlags)?.GetValue(null, null) as bool? ?? false;
                    var refresh = loader.GetMethod("RefreshSongs",
                        BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(bool) }, null);
                    if (refresh == null)
                        throw new MissingMethodException("SongCore Loader.RefreshSongs(bool) was not found.");

                    if (!loading)
                    {
                        refresh.Invoke(instance, new object[] { false });
                        refreshRequested = true;
                        Debug.Log("[RiftPulse] Requested one SongCore incremental refresh for map " + mapHash + ".");
                    }
                    else
                    {
                        Debug.Log("[RiftPulse] Waiting for the SongCore scan already in progress before requesting the map refresh.");
                    }

                    initial.TrySetResult(false);
                }
                catch (Exception exception)
                {
                    initial.TrySetException(exception);
                }
            }))
                throw new InvalidOperationException("The BSR panel is not active, so SongCore cannot be refreshed.");

            if (await initial.Task.ConfigureAwait(false))
                return true;

            // SongCore 3.15.3 exposes AreSongsLoaded / AreSongsLoading as its
            // authoritative completion state. Poll those properties on Unity's
            // main thread rather than depending on a reflected event subscription.
            const int maxAttempts = 360; // 90 seconds at 250 ms
            for (var attempt = 0; attempt < maxAttempts; attempt++)
            {
                var check = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                if (!MainThread(() =>
                {
                    try
                    {
                        var loader = GetSongCoreLoaderType();
                        if (loader == null)
                            throw new InvalidOperationException("SongCore unloaded while indexing the downloaded map.");

                        var sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? string.Empty;
                        if (string.Equals(sceneName, "GameCore", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("The map is installed. Return to the Beat Saber main menu to let SongCore finish indexing it.");

                        if (IsSongCoreMapInstalled(mapHash))
                        {
                            check.TrySetResult(true);
                            return;
                        }

                        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                        var loading = loader.GetProperty("AreSongsLoading", flags)?.GetValue(null, null) as bool? ?? false;
                        var loaded = loader.GetProperty("AreSongsLoaded", flags)?.GetValue(null, null) as bool? ?? false;

                        if (!loading && loaded)
                        {
                            if (!refreshRequested)
                            {
                                var instance = GetSongCoreLoaderInstance(loader);
                                var refresh = loader.GetMethod("RefreshSongs",
                                    BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(bool) }, null);
                                if (instance == null || refresh == null)
                                    throw new MissingMethodException("SongCore could not start the incremental refresh.");
                                refresh.Invoke(instance, new object[] { false });
                                refreshRequested = true;
                                Debug.Log("[RiftPulse] Existing SongCore scan completed; requested one incremental refresh for the downloaded map.");
                            }
                            else
                            {
                                completedScanWithoutMap = true;
                            }
                        }

                        check.TrySetResult(false);
                    }
                    catch (Exception exception)
                    {
                        check.TrySetException(exception);
                    }
                }))
                    throw new InvalidOperationException("The BSR panel closed before SongCore indexing could be verified.");

                if (await check.Task.ConfigureAwait(false))
                    return true;
                if (completedScanWithoutMap)
                {
                    Debug.LogWarning("[RiftPulse] SongCore completed its incremental scan but did not register map hash " + mapHash + ".");
                    return false;
                }

                if (attempt % 8 == 0)
                {
                    var seconds = attempt / 4;
                    MainThread(() =>
                    {
                        if (_instance != null && _instance._status != null)
                            _instance._status.text = refreshRequested
                                ? "SongCore is indexing the map... " + seconds + "s"
                                : "Waiting for SongCore's current scan... " + seconds + "s";
                    });
                }

                await Task.Delay(250).ConfigureAwait(false);
            }

            Debug.LogWarning("[RiftPulse] Timed out waiting for SongCore to finish indexing map " + mapHash + ".");
            return false;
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
                if (lookup == null) return false;
                return lookup.Invoke(null, new object[] { mapHash.ToUpperInvariant() }) != null
                    || lookup.Invoke(null, new object[] { mapHash }) != null;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] SongCore installed-map lookup failed: " + exception.Message);
                return false;
            }
        }
        private static Type? GetPlaylistManagerType()
        {
            const string typeName = "BeatSaberPlaylistsLib.PlaylistManager";
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(typeName, false))
                .FirstOrDefault(candidate => candidate != null);
            if (type != null) return type;
            try { return Assembly.Load("BeatSaberPlaylistsLib").GetType(typeName, false); }
            catch { return null; }
        }

        private static object? GetDefaultPlaylistManager()
        {
            var managerType = GetPlaylistManagerType();
            return managerType?.GetProperty("DefaultManager", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                ?.GetValue(null, null);
        }

        private static void StoreAndRefreshSessionPlaylist(object manager, object playlist)
        {
            var managerType = manager.GetType();
            var store = managerType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method =>
                {
                    var parameters = method.GetParameters();
                    return method.Name == "StorePlaylist" && parameters.Length == 2 &&
                        parameters[0].ParameterType.IsInstanceOfType(playlist) &&
                        parameters[1].ParameterType == typeof(bool);
                });
            if (store == null)
                throw new MissingMethodException("PlaylistManager does not expose StorePlaylist(IPlaylist, bool).");
            store.Invoke(manager, new object[] { playlist, false });

            var refresh = managerType.GetMethod("RequestRefresh", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(string) }, null);
            refresh?.Invoke(manager, new object[] { "RiftPulse" });
        }

        private static void RemovePreviousSessionPlaylists(object manager)
        {
            var managerType = manager.GetType();
            var getAllPlaylists = managerType.GetMethod("GetAllPlaylists",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);
            if (getAllPlaylists == null)
                throw new MissingMethodException("PlaylistManager does not expose GetAllPlaylists().");

            var playlists = getAllPlaylists.Invoke(manager, null) as System.Collections.IEnumerable;
            if (playlists == null)
                throw new InvalidOperationException("PlaylistManager did not return its playlist collection.");

            var deletePlaylist = managerType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method =>
                {
                    var parameters = method.GetParameters();
                    return method.Name == "DeletePlaylist" && parameters.Length == 1 &&
                        parameters[0].ParameterType.FullName == "BeatSaberPlaylistsLib.Types.IPlaylist";
                });
            if (deletePlaylist == null)
                throw new MissingMethodException("PlaylistManager does not expose DeletePlaylist(IPlaylist).");

            var removed = 0;
            foreach (var playlist in playlists)
            {
                if (playlist == null) continue;
                var playlistType = playlist.GetType();
                var filename = playlistType.GetProperty("Filename")?.GetValue(playlist, null) as string ?? string.Empty;
                if (!filename.StartsWith("RiftPulse-Session-", StringComparison.OrdinalIgnoreCase))
                    continue;

                var author = playlistType.GetProperty("Author")?.GetValue(playlist, null) as string ?? string.Empty;
                var description = playlistType.GetProperty("Description")?.GetValue(playlist, null) as string ?? string.Empty;
                if (!string.Equals(author, "RiftPulse", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(description,
                        "Songs requested during this Beat Saber session. Created by RiftPulse.",
                        StringComparison.Ordinal))
                {
                    Debug.LogWarning("[RiftPulse] Leaving similarly named playlist untouched because its ownership metadata does not match: " + filename);
                    continue;
                }

                deletePlaylist.Invoke(manager, new[] { playlist });
                removed++;
                Debug.Log("[RiftPulse] Removed previous session playlist: " + filename + ".bplist");
            }

            var refresh = managerType.GetMethod("RequestRefresh", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(string) }, null);
            refresh?.Invoke(manager, new object[] { "RiftPulse startup session reset" });
            Debug.Log("[RiftPulse] Previous session playlist cleanup complete. Removed " + removed +
                " RiftPulse playlist file(s); downloaded CustomLevels were not modified.");
        }

        private static object? EnsureSessionPlaylist()
        {
            if (_sessionPlaylist != null) return _sessionPlaylist;
            if (Time.realtimeSinceStartup < _nextSessionPlaylistAttemptAt) return null;

            _nextSessionPlaylistAttemptAt = Time.realtimeSinceStartup + 15f;
            try
            {
                var manager = GetDefaultPlaylistManager();
                if (manager == null)
                    throw new InvalidOperationException("PlaylistManager is unavailable. Make sure PlaylistManager is installed and enabled.");

                if (!_sessionPlaylistCleanupComplete)
                {
                    RemovePreviousSessionPlaylists(manager);
                    _sessionPlaylistCleanupComplete = true;
                }

                var now = DateTime.Now;
                var stamp = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                var title = "RiftPulse Requests - " + now.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
                var fileName = "RiftPulse-Session-" + stamp + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                var create = manager.GetType().GetMethod("CreatePlaylist",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string) }, null);
                if (create == null)
                    throw new MissingMethodException("PlaylistManager does not expose CreatePlaylist(fileName, title, author, cover, description).");

                var playlist = create.Invoke(manager, new object[] {
                    fileName, title, "RiftPulse", string.Empty,
                    "Songs requested during this Beat Saber session. Created by RiftPulse."
                });
                if (playlist == null)
                    throw new InvalidOperationException("The playlist library did not create a session playlist.");

                var setCover = playlist.GetType().GetMethod("SetCover", new[] { typeof(byte[]) });
                if (setCover == null) throw new MissingMethodException("PlaylistManager playlist does not expose SetCover(byte[]).");
                setCover.Invoke(playlist, new object[] { LoadSessionPlaylistCover() });
                var duplicates = playlist.GetType().GetProperty("AllowDuplicates");
                if (duplicates != null && duplicates.CanWrite) duplicates.SetValue(playlist, false, null);
                StoreAndRefreshSessionPlaylist(manager, playlist);

                _sessionPlaylist = playlist;
                var filename = playlist.GetType().GetProperty("Filename")?.GetValue(playlist, null) as string ?? fileName;
                Debug.Log("[RiftPulse] Created session playlist: " + title + " (" + filename + ")");
                if (_instance != null && _instance._status != null)
                    _instance._status.text = "RiftPulse session playlist ready. New requests will be added here.";
                return playlist;
            }
            catch (Exception exception)
            {
                Debug.LogError("[RiftPulse] Could not create the session playlist: " + exception);
                if (_instance != null && _instance._status != null)
                    _instance._status.text = "Session playlist unavailable: " + exception.GetBaseException().Message;
                return null;
            }
        }

        private static byte[] LoadSessionPlaylistCover()
        {
            const string resourceName = "RiftPulse.Pcvr.Bsr.RiftPulsePlaylistCover.png";
            using (var stream = typeof(RiftPulseSongRequestPanel).Assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new FileNotFoundException("The embedded RiftPulse playlist cover is missing.", resourceName);
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        private static bool AddDownloadedSongToSessionPlaylist(string mapHash, string songName, object level)
        {
            var playlist = EnsureSessionPlaylist();
            if (playlist == null) return false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var levelType = level.GetType();
            var levelId = levelType.GetProperty("levelID", flags)?.GetValue(level, null) as string
                ?? levelType.GetField("levelID", flags)?.GetValue(level) as string;
            var songKey = !string.IsNullOrWhiteSpace(levelId)
                ? levelId!
                : "custom_level_" + mapHash.ToUpperInvariant();

            // PlaylistManager and SongCore both use the full SHA-1 content hash.
            // The song key is the indexed custom_level identifier used by the
            // native preview/list UI; the mapper field is intentionally blank
            // when BeatSaver metadata has not supplied a trusted uploader name.
            var add = playlist.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method => method.Name == "Add" && method.GetParameters().Length == 4 &&
                    method.GetParameters().All(parameter => parameter.ParameterType == typeof(string)));
            if (add == null) throw new MissingMethodException("PlaylistManager playlist does not expose Add(hash, name, key, mapper).");
            var addedEntry = add.Invoke(playlist, new object[] { mapHash.ToUpperInvariant(), songName, songKey, string.Empty });
            var songsProperty = playlist.GetType().GetProperty("Songs", flags);
            var songs = songsProperty?.GetValue(playlist, null) as System.Collections.IList;
            if (songs == null)
                throw new MissingMemberException("PlaylistManager playlist does not expose its mutable Songs list.");

            // PlaylistManager's native playlist collection supports IList.Insert.
            // Move the requested entry to index zero so newest requests always sit
            // at the top, including when the song was already present in the list.
            var addedIndex = -1;
            for (var index = 0; index < songs.Count; index++)
            {
                if (ReferenceEquals(songs[index], addedEntry))
                {
                    addedIndex = index;
                    break;
                }
            }
            if (addedIndex < 0)
            {
                var normalizedHash = mapHash.ToUpperInvariant();
                for (var index = 0; index < songs.Count; index++)
                {
                    var entry = songs[index];
                    if (entry == null) continue;
                    var entryType = entry.GetType();
                    var entryHash = entryType.GetProperty("_serializedHash", flags)?.GetValue(entry, null) as string
                        ?? entryType.GetField("_serializedHash", flags)?.GetValue(entry) as string;
                    if (string.Equals(entryHash, normalizedHash, StringComparison.OrdinalIgnoreCase))
                    {
                        addedEntry = entry;
                        addedIndex = index;
                        break;
                    }
                }
            }
            if (addedIndex < 0 || addedEntry == null)
                throw new InvalidOperationException("PlaylistManager did not return or store the newly added song entry.");

            songs.RemoveAt(addedIndex);
            songs.Insert(0, addedEntry);
            // Persist and ask PlaylistManager to rebuild the native pack list.
            // Avoid PlaylistChanged: its per-playlist updater assumes the main
            // menu collection array is initialized and can throw on fresh sessions.
            var manager = GetDefaultPlaylistManager();
            if (manager == null) throw new InvalidOperationException("PlaylistManager became unavailable while adding the request.");
            StoreAndRefreshSessionPlaylist(manager, playlist);
            Debug.Log("[RiftPulse] Added downloaded song to session playlist: " + songName + " / " + mapHash);
            return true;
        }

        private static void BeginAutoOpenDownloadedSong(SongRequest item, string mapHash)
        {
            // The session playlist is created once during BSR startup. A request
            // only queues a playlist update after SongCore confirms the map exists.
            _pendingSongAutoOpen = true;
            _pendingSongFlowPresented = false;
            _pendingSongAddedToPlaylist = false;
            
            _pendingSongHash = mapHash ?? string.Empty;
            _pendingSongName = item.Song ?? string.Empty;
            _nextSongAttemptAt = Time.realtimeSinceStartup + 1.5f;
            if (_instance != null && _instance._status != null)
                _instance._status.text = "Installed " + item.Song + ". Adding it to your RiftPulse session playlist...";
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
                if (loader == null || GetSongCoreLoaderInstance(loader) == null)
                {
                    SetAutoOpenStatus("Song installed. Waiting for SongCore...");
                    return;
                }

                const BindingFlags staticFlags = BindingFlags.Public | BindingFlags.Static;
                var isLoading = loader.GetProperty("AreSongsLoading", staticFlags)
                    ?.GetValue(null, null) as bool? ?? false;
                var songsLoaded = loader.GetProperty("AreSongsLoaded", staticFlags)
                    ?.GetValue(null, null) as bool? ?? false;
                if (isLoading || !songsLoaded)
                {
                    SetAutoOpenStatus("Song installed. Waiting for SongCore to finish indexing...");
                    return;
                }

                var hash = _pendingSongHash;
                var getLevel = loader.GetMethod("GetLevelByHash", staticFlags, null, new[] { typeof(string) }, null);
                var level = getLevel?.Invoke(null, new object[] { hash.ToUpperInvariant() })
                    ?? getLevel?.Invoke(null, new object[] { hash });
                if (level == null)
                {
                    SetAutoOpenStatus("Song installed. Waiting for the indexed map...");
                    return;
                }

                if (!_pendingSongAddedToPlaylist)
                {
                    if (!AddDownloadedSongToSessionPlaylist(hash, _pendingSongName, level))
                    {
                        SetAutoOpenStatus("Song indexed. Waiting to create the RiftPulse session playlist...");
                        return;
                    }
                    _pendingSongAddedToPlaylist = true;
                }

                // Add fresh downloads to the session playlist even when the
                // request finishes during gameplay. Navigation is deferred until
                // the player returns to the menu, but playlist persistence is not.
                var sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? string.Empty;
                if (string.Equals(sceneName, "GameCore", StringComparison.OrdinalIgnoreCase))
                {
                    SetAutoOpenStatus("Added " + _pendingSongName + " to RiftPulse Requests. Return to the menu to open its preview.");
                    return;
                }

                var mainFlow = Resources.FindObjectsOfTypeAll<MainFlowCoordinator>()
                    .FirstOrDefault(value => value != null && value.gameObject != null && value.gameObject.activeInHierarchy);
                if (mainFlow == null)
                {
                    SetAutoOpenStatus("Song added to the session playlist. Waiting for the main menu...");
                    return;
                }

                var soloField = typeof(MainFlowCoordinator).GetField(
                    "_soloFreePlayFlowCoordinator", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var soloFlow = soloField?.GetValue(mainFlow) as LevelSelectionFlowCoordinator;
                if (soloFlow == null)
                {
                    SetAutoOpenStatus("Song added to the session playlist. Waiting for Beat Saber's Solo menu...");
                    return;
                }

                var transitionProperty = typeof(FlowCoordinator).GetProperty(
                    "isInTransition", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (transitionProperty != null &&
                    ((transitionProperty.GetValue(mainFlow, null) is bool mainTransition && mainTransition) ||
                     (transitionProperty.GetValue(soloFlow, null) is bool soloTransition && soloTransition)))
                {
                    SetAutoOpenStatus("Song added to the playlist. Waiting for the song browser to finish opening...");
                    return;
                }

                var playlist = _sessionPlaylist;
                if (playlist == null)
                {
                    SetAutoOpenStatus("Waiting for the RiftPulse session playlist...");
                    return;
                }

                var playlistPack = playlist.GetType().GetProperty("PlaylistLevelPack", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.GetValue(playlist, null);
                if (playlistPack == null)
                {
                    SetAutoOpenStatus("Song added to RiftPulse Requests. Waiting for PlaylistManager to refresh the pack...");
                    return;
                }

                var stateType = typeof(LevelSelectionFlowCoordinator).GetNestedType(
                    "State", BindingFlags.Public | BindingFlags.NonPublic);
                if (stateType == null)
                    throw new MissingMemberException("Beat Saber song-selection state is unavailable.");

                // Force the Solo browser into Custom Songs before presenting the
                // session pack. State(pack, level) leaves the category implicit and
                // can reopen the normal Music Packs list on Beat Saber 1.40.8.
                const BindingFlags stateFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var categoryField = stateType.GetField("levelCategory", stateFlags);
                var nullableCategoryType = categoryField?.FieldType;
                var categoryType = nullableCategoryType == null
                    ? null
                    : Nullable.GetUnderlyingType(nullableCategoryType) ?? nullableCategoryType;
                if (categoryField == null || categoryType == null || !categoryType.IsEnum)
                    throw new MissingMemberException("Beat Saber song-selection category is unavailable.");

                var customSongsCategory = Enum.Parse(categoryType, "CustomSongs");
                var nullableCategory = Activator.CreateInstance(nullableCategoryType!, new[] { customSongsCategory });

                var getBeatmapKeys = level.GetType().GetMethod("GetBeatmapKeys", stateFlags, null, Type.EmptyTypes, null);
                var beatmapKeys = getBeatmapKeys?.Invoke(level, null) as System.Collections.IEnumerable;
                var selectedBeatmapKey = beatmapKeys?.Cast<object>().FirstOrDefault();
                if (selectedBeatmapKey == null)
                    throw new InvalidOperationException("SongCore indexed the map, but Beat Saber did not expose a selectable difficulty key.");

                var beatmapKeyType = selectedBeatmapKey.GetType();
                var stateConstructor = stateType.GetConstructors(stateFlags)
                    .FirstOrDefault(constructor =>
                    {
                        var parameters = constructor.GetParameters();
                        return parameters.Length == 4 &&
                            parameters[0].ParameterType == nullableCategoryType &&
                            parameters[1].ParameterType.IsInstanceOfType(playlistPack) &&
                            parameters[2].ParameterType.IsByRef &&
                            parameters[2].ParameterType.GetElementType() == beatmapKeyType &&
                            parameters[3].ParameterType.IsInstanceOfType(level);
                    });
                if (stateConstructor == null)
                    throw new MissingMethodException("Beat Saber does not expose State(CustomSongs, BeatmapLevelPack, BeatmapKey, BeatmapLevel).");

                var state = stateConstructor.Invoke(new[] { nullableCategory!, playlistPack, selectedBeatmapKey, level });
                Debug.Log("[RiftPulse] Opening Custom Songs category with the RiftPulse session playlist pack.");
                var setup = typeof(LevelSelectionFlowCoordinator).GetMethod(
                    "Setup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { stateType }, null);
                if (setup == null)
                    throw new MissingMethodException("Beat Saber does not expose LevelSelectionFlowCoordinator.Setup(State).");

                var activatedProperty = typeof(FlowCoordinator).GetProperty(
                    "isActivated", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var isActivated = activatedProperty?.GetValue(soloFlow, null) is bool active && active;

                if (!_pendingSongFlowPresented)
                {
                    setup.Invoke(soloFlow, new[] { state });
                    if (!isActivated)
                    {
                        var present = typeof(MainFlowCoordinator).GetMethod(
                            "PresentFlowCoordinatorOrAskForTutorial",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                            null, new[] { typeof(FlowCoordinator) }, null);
                        if (present == null)
                            throw new MissingMethodException("Beat Saber does not expose its native Solo presentation method.");
                        present.Invoke(mainFlow, new object[] { soloFlow });
                    }
                    _pendingSongFlowPresented = true;
                    SetAutoOpenStatus("Opening RiftPulse Requests and preparing " + _pendingSongName + " preview...");
                    return;
                }

                if (!isActivated)
                {
                    SetAutoOpenStatus("RiftPulse playlist is opening. Waiting for the song browser...");
                    return;
                }

                var navigationField = typeof(LevelSelectionFlowCoordinator).GetField(
                    "levelSelectionNavigationController",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var navigation = navigationField?.GetValue(soloFlow);
                if (navigation == null)
                {
                    SetAutoOpenStatus("RiftPulse playlist opened. Waiting for its song list...");
                    return;
                }

                var collectionField = navigation.GetType().GetField(
                    "_levelCollectionNavigationController",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var collectionNavigation = collectionField?.GetValue(navigation);
                if (collectionNavigation == null)
                {
                    SetAutoOpenStatus("RiftPulse playlist opened. Waiting for its preview panel...");
                    return;
                }

                var selectLevel = collectionNavigation.GetType().GetMethod(
                    "SelectLevel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { level.GetType() }, null);
                if (selectLevel == null)
                    throw new MissingMethodException("Beat Saber does not expose the native playlist SelectLevel(BeatmapLevel) handler.");

                selectLevel.Invoke(collectionNavigation, new[] { level });

                var addedSongName = _pendingSongName;
                _pendingSongAutoOpen = false;
                _pendingSongFlowPresented = false;
                _pendingSongAddedToPlaylist = false;
                
                    _pendingSongHash = string.Empty;
                _pendingSongName = string.Empty;
                Debug.Log("[RiftPulse] Opened RiftPulse session playlist and selected downloaded preview: " + addedSongName);
                SetAutoOpenStatus("Added " + addedSongName + " to RiftPulse Requests. Song preview opened.");
            }
            catch (Exception exception)
            {
                var message = exception.GetBaseException().Message;
                Debug.LogError("[RiftPulse] Session playlist handoff stopped safely: " + exception);
                _pendingSongAutoOpen = false;
                _pendingSongFlowPresented = false;
                _pendingSongAddedToPlaylist = false;
                
                    _pendingSongHash = string.Empty;
                _pendingSongName = string.Empty;
                SetAutoOpenStatus("Song remains installed. Playlist preview could not open safely: " + message);
            }
        }

        private void SetAutoOpenStatus(string message)
        {
            if (_status != null && _status.text != message)
                _status.text = message;
        }

        private static bool MainThread(Action action)
        {
            var instance = _instance;
            if (instance == null) return false;
            instance._pendingUi.Enqueue(action);
            return true;
        }

        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _pendingUi = new System.Collections.Concurrent.ConcurrentQueue<Action>();

        private void LateUpdate()
        {
            while (_pendingUi.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception exception)
                {
                    Debug.LogWarning("[RiftPulse] BSR main-thread update failed: " + exception.Message);
                }
            }
            // PlaylistManager may finish loading after the BSR module is initialized.
            // Retry session playlist creation at a throttled interval until available.
            if (_sessionPlaylist == null) EnsureSessionPlaylist();

            // Run the post-install handoff from Unity's main thread after SongCore
            // indexes the map and Beat Saber is ready to show the playlist preview.
            TryOpenPendingDownloadedSong();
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
            _historyTabButton = null;
            _previousPageButton = null;
            _nextPageButton = null;
            _rowButtons.Clear();
        }
    }
}
