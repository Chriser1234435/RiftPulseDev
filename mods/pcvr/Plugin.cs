using System;
using IPA;
using IPA.Logging;
using BeatSaberMarkupLanguage.MenuButtons;
using BeatSaberMarkupLanguage.Util;

namespace RiftPulse.Pcvr
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        private MenuButton? _menuButton;
        private Logger? _logger;
        internal static Logger? Log { get; private set; }
        private bool _enabled;
        private UnityEngine.GameObject? _menuWatcherHost;

        [Init]
        public void Initialize(Logger logger)
        {
            _logger = logger;
            Log = logger;
            _logger.Info("RiftPulse PCVR initialized.");
        }

        [OnEnable]
        public void OnEnable()
        {
            if (_enabled) return;
            _enabled = true;

            // Keep a tiny scene watcher alive across BS soft restarts. BSML's menu
            // registry can be rebuilt after the plugin's one-time OnEnable callback.
            try
            {
                _menuWatcherHost = new UnityEngine.GameObject("RiftPulse Menu Button Watcher");
                UnityEngine.Object.DontDestroyOnLoad(_menuWatcherHost);
                _menuWatcherHost.AddComponent<RiftPulseMenuButtonWatcher>().Initialize(this);
                _menuWatcherHost.AddComponent<RiftPulseModuleSettingsWatcher>();
            }
            catch (Exception exception)
            {
                _logger?.Warn("Could not start the menu-button recovery watcher: " + exception.Message);
            }

            // BSML creates its menu singletons during main-menu initialization.
            // Subscribe while the plugin is enabled and register only when BSML
            // signals that those instances are ready.
            MainMenuAwaiter.MainMenuInitializing -= OnMainMenuInitializing;
            MainMenuAwaiter.MainMenuInitializing += OnMainMenuInitializing;
            // A soft restart may re-enable the plugin after BSML's menu-ready
            // event already fired. Register against the live registry immediately.
            try
            {
                if (MenuButtons.Instance != null)
                    OnMainMenuInitializing();
                else
                    _logger?.Info("Waiting for BSML main-menu initialization.");
            }
            catch (InvalidOperationException)
            {
                // BSML throws while its menu registry is being constructed.
                // The MainMenuInitializing subscription above will retry once ready.
                _logger?.Info("BSML menu registry is not ready yet; waiting for MainMenuInitializing.");
            }
        }

        private void OnMainMenuInitializing()
        {
            try
            {
                var menuButtons = MenuButtons.Instance;
                if (menuButtons == null)
                {
                    _logger?.Error("BSML raised MainMenuInitializing but MenuButtons.Instance was null; RiftPulse menu button was not registered.");
                    return;
                }

                // A soft restart can rebuild BSML's menu registry while the plugin
                // instance survives. The old MenuButton reference is then stale;
                // discard it and register against the current registry every time.
                if (_menuButton != null)
                {
                    try { menuButtons.UnregisterButton(_menuButton); }
                    catch (Exception exception)
                    {
                        _logger?.Warn("Previous RiftPulse menu button was already detached: " + exception.Message);
                    }
                    _menuButton = null;
                }

                var button = new MenuButton("RiftPulse", ShowRiftPulse);
                menuButtons.RegisterButton(button);
                _menuButton = button;
                _logger?.Info("RiftPulse menu button registered in the Beat Saber main-menu mods panel.");
            }
            catch (Exception exception)
            {
                _logger?.Error("Failed to register the RiftPulse main-menu button: " + exception);
            }
        }

        internal void RecoverMenuButtonAfterSoftRestart()
        {
            if (!_enabled) return;
            OnMainMenuInitializing();
        }

        private void ShowRiftPulse()
        {
            try
            {
                RiftPulseFlowCoordinator.Present();
            }
            catch (Exception exception)
            {
                _logger?.Error("Failed to open the RiftPulse menu: " + exception);
            }
        }

        [OnDisable]
        public void OnDisable()
        {
            if (!_enabled) return;
            _enabled = false;
            if (_menuWatcherHost != null)
            {
                UnityEngine.Object.Destroy(_menuWatcherHost);
                _menuWatcherHost = null;
            }
            MainMenuAwaiter.MainMenuInitializing -= OnMainMenuInitializing;

            try
            {
                var menuButtons = MenuButtons.Instance;
                if (_menuButton != null && menuButtons != null)
                {
                    menuButtons.UnregisterButton(_menuButton);
                }
            }
            catch (Exception exception)
            {
                _logger?.Warn("Could not unregister the RiftPulse menu button during disable: " + exception.Message);
            }
            finally
            {
                _menuButton = null;
            }
        }

        [OnExit]
        public void Shutdown()
        {
            OnDisable();
            _logger?.Info("RiftPulse PCVR shut down.");
        }
    }

    /// <summary>
    /// Recovers the BSML Mods-panel button after Beat Saber rebuilds its menu
    /// scene without re-enabling IPA plugins.
    /// </summary>
    internal sealed class RiftPulseMenuButtonWatcher : UnityEngine.MonoBehaviour
    {
        private Plugin? _plugin;
        private bool _wasInMenu;
        private float _recoverAt;
        private string _lastScene = string.Empty;

        internal void Initialize(Plugin plugin)
        {
            _plugin = plugin;
            _wasInMenu = false;
            _recoverAt = 0f;
        }

        private void Update()
        {
            if (_plugin == null) return;
            var sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? string.Empty;
            var isMenuScene = sceneName.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) >= 0;
            var sceneChanged = !string.Equals(sceneName, _lastScene, StringComparison.Ordinal);
            _lastScene = sceneName;

            if (!isMenuScene)
            {
                _wasInMenu = false;
                return;
            }

            if (!_wasInMenu || sceneChanged)
            {
                _wasInMenu = true;
                _recoverAt = UnityEngine.Time.unscaledTime + 1.25f;
                return;
            }

            if (_recoverAt <= 0f || UnityEngine.Time.unscaledTime < _recoverAt) return;
            _recoverAt = 0f;
            _plugin.RecoverMenuButtonAfterSoftRestart();
        }
    }

    internal sealed class RiftPulseModuleSettingsWatcher : UnityEngine.MonoBehaviour
    {
        private float _nextStartupPanelCheck;
        private bool _startupPanelsOpened;

        private void Update()
        {
            RiftPulseFlowCoordinator.ActivePairingView?.PollAccountSettingsIfDue();
            RiftPulseModuleRegistry.Chat?.Update();
            RiftPulseModuleRegistry.Audio?.Update();
            RiftPulseDeviceFeedRuntime.Update();

            // Open enabled panels automatically once the camera and module
            // adapters are ready. Persisted OFF states are always respected.
            if (_startupPanelsOpened || UnityEngine.Time.realtimeSinceStartup < _nextStartupPanelCheck) return;
            _nextStartupPanelCheck = UnityEngine.Time.realtimeSinceStartup + 1.0f;
            if (!RiftPulseBsmlReadiness.IsReady) return;
            if (!RiftPulsePcvrPlacementReadiness.TryGetReadyCamera(out _)) return;

            var modules = RiftPulsePcvrConfigStore.Data.modules;
            if (modules.chat && RiftPulseModuleRegistry.Chat != null)
            {
                RiftPulseModuleRegistry.Chat.Initialize();
                RiftPulseModuleRegistry.Chat.OpenPanel();
            }
            if (modules.bsr && RiftPulseModuleRegistry.Bsr != null)
            {
                RiftPulseModuleRegistry.Bsr.Initialize();
                RiftPulseModuleRegistry.Bsr.OpenPanel();
            }

            if ((!modules.chat || RiftPulseModuleRegistry.Chat != null) &&
                (!modules.bsr || RiftPulseModuleRegistry.Bsr != null))
                _startupPanelsOpened = true;
        }
    }}
