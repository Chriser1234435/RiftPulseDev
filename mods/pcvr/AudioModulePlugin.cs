using System.Threading.Tasks;
using IPA;

namespace RiftPulse.Pcvr
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class AudioModulePlugin
    {
        private AudioModuleAdapter? _module;
        [Init] public void Initialize() { }

        [OnEnable]
        public void OnEnable()
        {
            if (_module != null) return;
            RiftPulsePcvrConfigStore.EnsureLoaded();
            _module = new AudioModuleAdapter();
            RiftPulseModuleRegistry.Register(_module);
        }

        [OnDisable]
        public void OnDisable()
        {
            var module = _module;
            _module = null;
            if (module != null) RiftPulseModuleRegistry.Unregister("audio", module);
        }

        [OnExit] public void Shutdown() => OnDisable();
    }

    internal sealed class AudioModuleAdapter : IRiftPulseAudioModule
    {
        private bool _initialized;

        public string Id => "audio";
        public string Title => "AUDIO & EVENTS";
        public string Description => "Text-to-speech and stream alerts.";
        public int SortOrder => 30;
        public bool Enabled => !RiftPulsePcvrConfigStore.Data.modules.initialized || RiftPulsePcvrConfigStore.Data.modules.audio;
        public bool TtsEnabled => RiftPulseAudioRuntime.TtsEnabled;
        public bool SoundAlertsEnabled => RiftPulseAudioRuntime.SoundAlertsEnabled;
        public float TtsRate => RiftPulseAudioRuntime.TtsRate;
        public float TtsPitch => RiftPulseAudioRuntime.TtsPitch;
        public float TtsVolume => RiftPulseAudioRuntime.TtsVolume;
        public float SoundMasterVolume => RiftPulseAudioRuntime.SoundMasterVolume;
        public float SoundEventVolume(string eventKind) => RiftPulseAudioRuntime.SoundEventVolume(eventKind);

        public void Initialize()
        {
            if (_initialized) return;
            RiftPulseDeviceFeedRuntime.FeedReceived += OnFeedReceived;
            RiftPulseDeviceFeedRuntime.FeedStatus += OnFeedStatus;
            _initialized = true;
        }

        private void OnFeedReceived(string json) => RiftPulseAudioRuntime.ProcessFeed(json);
        private void OnFeedStatus(string status) { }

        public void Shutdown()
        {
            if (!_initialized) return;
            RiftPulseDeviceFeedRuntime.FeedReceived -= OnFeedReceived;
            RiftPulseDeviceFeedRuntime.FeedStatus -= OnFeedStatus;
            _initialized = false;
        }

        public void OpenSettings()
        {
            Initialize();
            RiftPulseFlowCoordinator.ShowAudioSettings();
        }

        public void OpenPanel() => OpenSettings();
        public void Recenter() { }
        public void RefreshNow() => RiftPulseAudioRuntime.RefreshNow();

        public void Update()
        {
            if (!Enabled)
            {
                Shutdown();
                return;
            }

            Initialize();
            RiftPulseAudioRuntime.Update();
        }

        public void ProcessFeed(string json) => RiftPulseAudioRuntime.ProcessFeed(json);
        public void TestTtsPreview() => RiftPulseAudioRuntime.TestTtsPreview();
        public void TestSoundPreview(string eventKind) => RiftPulseAudioRuntime.TestSoundPreview(eventKind);
        public Task SetFeatureEnabledAsync(string feature, bool enabled) =>
            RiftPulseAudioRuntime.SetFeatureEnabledAsync(feature, enabled);
        public Task SetNumericSettingAsync(string feature, string field, float value, string? eventKind = null) =>
            RiftPulseAudioRuntime.SetNumericSettingAsync(feature, field, value, eventKind);
        public Task DownloadAllSoundsAsync() => RiftPulseAudioRuntime.DownloadAllSoundsAsync();
    }
}
