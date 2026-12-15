using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

namespace RiftPulse.Pcvr
{
    public interface IRiftPulseModule
    {
        string Id { get; }
        string Title { get; }
        string Description { get; }
        int SortOrder { get; }
        void Initialize();
        void Shutdown();
        void OpenSettings();
        void OpenPanel();
        void Recenter();
    }

    public interface IRiftPulseChatModule : IRiftPulseModule
    {
        bool Enabled { get; }
        float X { get; }
        float Y { get; }
        float Z { get; }
        float Width { get; }
        float Height { get; }
        float TextSize { get; }
        float Padding { get; }
        float RotationX { get; }
        float RotationY { get; }
        float RotationZ { get; }
        Color TwitchColor { get; }
        Color TikTokColor { get; }
        Color YouTubeColor { get; }
        int NameColorMode { get; }
        string NameColorModeLabel { get; }
        bool ReverseChatOrder { get; }
        bool ShowPlatformOriginColor { get; }
        bool EditingGameplayProfile { get; }
        IReadOnlyList<string> ModerationKeys { get; }
        bool GetFeature(string feature);
        void SetFeature(string feature, bool value);
        void SetX(float value);
        void SetY(float value);
        void SetZ(float value);
        void SetWidth(float value);
        void SetHeight(float value);
        void SetRotationX(float value);
        void SetRotationY(float value);
        void SetRotationZ(float value);
        void SetTextSize(float value);
        void SetPadding(float value);
        void SetTwitchR(float value);
        void SetTwitchG(float value);
        void SetTwitchB(float value);
        void SetTikTokR(float value);
        void SetTikTokG(float value);
        void SetTikTokB(float value);
        void SetYouTubeR(float value);
        void SetYouTubeG(float value);
        void SetYouTubeB(float value);
        void ToggleNameColorMode();
        void ToggleReverseChatOrder();
        void TogglePlatformOriginColor();
        void BeginSettingsEdit();
        void EndSettingsEdit();
        void SelectSettingsProfile(bool gameplay);
        void Update();
        void ApplyEnabledState();
        void ApplyPreferences();
        void ReapplyLastFeed();
        void ShowColorPicker(string target);
        TMP_FontAsset? ResolvePanelFont();
    }

    public interface IRiftPulseBsrModule : IRiftPulseModule
    {
        bool EditingGameplayProfile { get; }
        float PanelWidth { get; set; }
        float PanelHeight { get; set; }
        void SetModuleEnabled(bool enabled);
        void BeginPlacementProfileEdit();
        void EndPlacementProfileEdit();
        void SelectPlacementProfile(bool gameplay);
    }

    public interface IRiftPulseAudioModule : IRiftPulseModule
    {
        bool TtsEnabled { get; }
        bool SoundAlertsEnabled { get; }
        float TtsRate { get; }
        float TtsPitch { get; }
        float TtsVolume { get; }
        float SoundMasterVolume { get; }
        float SoundEventVolume(string eventKind);
        void RefreshNow();
        void Update();
        void ProcessFeed(string json);
        void TestTtsPreview();
        void TestSoundPreview(string eventKind);
        Task SetFeatureEnabledAsync(string feature, bool enabled);
        Task SetNumericSettingAsync(string feature, string field, float value, string? eventKind = null);
        Task DownloadAllSoundsAsync();
    }

    public static class RiftPulseModuleRegistry
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, IRiftPulseModule> Installed =
            new Dictionary<string, IRiftPulseModule>(StringComparer.OrdinalIgnoreCase);

        public static event Action? ModulesChanged;

        public static IReadOnlyList<IRiftPulseModule> GetInstalledModules()
        {
            lock (Sync) return Installed.Values.OrderBy(module => module.SortOrder).ToArray();
        }

        public static IRiftPulseModule? Get(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            lock (Sync) return Installed.TryGetValue(id, out var module) ? module : null;
        }

        public static IRiftPulseChatModule? Chat => Get("chat") as IRiftPulseChatModule;
        public static IRiftPulseBsrModule? Bsr => Get("bsr") as IRiftPulseBsrModule;
        public static IRiftPulseAudioModule? Audio => Get("audio") as IRiftPulseAudioModule;

        public static bool IsInstalled(string id) => Get(id) != null;

        public static bool Register(IRiftPulseModule module)
        {
            if (module == null) throw new ArgumentNullException(nameof(module));
            if (string.IsNullOrWhiteSpace(module.Id))
                throw new ArgumentException("A RiftPulse module must have an ID.", nameof(module));

            lock (Sync)
            {
                if (Installed.TryGetValue(module.Id, out var existing))
                    return ReferenceEquals(existing, module);
                Installed.Add(module.Id, module);
            }

            Debug.Log("[RiftPulse] Module loaded: " + module.Id);
            NotifyChanged();
            return true;
        }

        public static bool Unregister(string id, IRiftPulseModule module)
        {
            if (string.IsNullOrWhiteSpace(id) || module == null) return false;
            lock (Sync)
            {
                if (!Installed.TryGetValue(id, out var existing) || !ReferenceEquals(existing, module))
                    return false;
                Installed.Remove(id);
            }

            try { module.Shutdown(); }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] Module shutdown failed (" + id + "): " + exception.Message);
            }
            Debug.Log("[RiftPulse] Module unloaded: " + id);
            NotifyChanged();
            return true;
        }

        public static bool TryOpenSettings(string id)
        {
            var module = Get(id);
            if (module == null) return false;
            try { module.Initialize(); module.OpenSettings(); return true; }
            catch (Exception exception)
            {
                Debug.LogError("[RiftPulse] Could not open " + id + " module: " + exception);
                return false;
            }
        }

        public static bool TryOpenPanel(string id)
        {
            var module = Get(id);
            if (module == null) return false;
            try { module.Initialize(); module.OpenPanel(); return true; }
            catch (Exception exception)
            {
                Debug.LogError("[RiftPulse] Could not open " + id + " panel: " + exception);
                return false;
            }
        }

        public static bool TryRecenter(string id)
        {
            var module = Get(id);
            if (module == null) return false;
            try { module.Initialize(); module.Recenter(); return true; }
            catch (Exception exception)
            {
                Debug.LogError("[RiftPulse] Could not recenter " + id + " module: " + exception);
                return false;
            }
        }

        public static void NotifyChanged()
        {
            try { ModulesChanged?.Invoke(); }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] A module availability listener failed: " + exception.Message);
            }
        }
    }
}
