using System.Collections.Generic;
using IPA;
using TMPro;
using UnityEngine;

namespace RiftPulse.Pcvr
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class ChatModulePlugin
    {
        private ChatModuleAdapter? _module;
        [Init] public void Initialize() { }

        [OnEnable]
        public void OnEnable()
        {
            if (_module != null) return;
            _module = new ChatModuleAdapter();
            RiftPulseModuleRegistry.Register(_module);
        }

        [OnDisable]
        public void OnDisable()
        {
            var module = _module;
            _module = null;
            if (module != null) RiftPulseModuleRegistry.Unregister("chat", module);
        }

        [OnExit] public void Shutdown() => OnDisable();
    }

    internal sealed class ChatModuleAdapter : IRiftPulseChatModule
    {
        private bool _initialized;
        private bool _subscribed;
        private bool? _lastEnabledState;

        public string Id => "chat";
        public string Title => "LIVE CHAT";
        public string Description => "Twitch, TikTok, and YouTube chat.";
        public int SortOrder => 10;
        public bool Enabled => RiftPulseChatPanelPreferences.Enabled;
        public float X => RiftPulseChatPanelPreferences.X;
        public float Y => RiftPulseChatPanelPreferences.Y;
        public float Z => RiftPulseChatPanelPreferences.Z;
        public float Width => RiftPulseChatPanelPreferences.Width;
        public float Height => RiftPulseChatPanelPreferences.Height;
        public float TextSize => RiftPulseChatPanelPreferences.TextSize;
        public float Padding => RiftPulseChatPanelPreferences.Padding;
        public float RotationX => RiftPulseChatPanelPreferences.RotationX;
        public float RotationY => RiftPulseChatPanelPreferences.RotationY;
        public float RotationZ => RiftPulseChatPanelPreferences.RotationZ;
        public Color TwitchColor => RiftPulseChatPanelPreferences.TwitchColor;
        public Color TikTokColor => RiftPulseChatPanelPreferences.TikTokColor;
        public Color YouTubeColor => RiftPulseChatPanelPreferences.YouTubeColor;
        public int NameColorMode => RiftPulseChatPanelPreferences.NameColorMode;
        public string NameColorModeLabel => RiftPulseChatPanelPreferences.NameColorModeLabel;
        public bool ReverseChatOrder => RiftPulseChatPanelPreferences.ReverseChatOrder;
        public bool ShowPlatformOriginColor => RiftPulseChatPanelPreferences.ShowPlatformOriginColor;
        public bool EditingGameplayProfile => RiftPulseChatPanelPreferences.EditingGameplayProfile;
        public IReadOnlyList<string> ModerationKeys => RiftPulseChatPanelPreferences.ModerationKeys;

        public void Initialize()
        {
            if (!_initialized)
            {
                RiftPulseChatPanel.Initialize();
                _initialized = true;
            }

            if (Enabled) SubscribeToFeed();
        }

        public void Update()
        {
            // This adapter is ticked by the Unity host. Reconcile only when the
            // effective setting changes; the old implementation initialized and
            // reapplied SetActive on every frame, including while menus were opening.
            var enabled = Enabled;
            if (_lastEnabledState.HasValue && _lastEnabledState.Value == enabled) return;
            _lastEnabledState = enabled;
            if (enabled) Initialize();
            else UnsubscribeFromFeed();
            RiftPulseChatPanelPreferences.ApplyEnabledState();
        }

        private void SubscribeToFeed()
        {
            if (_subscribed) return;
            RiftPulseDeviceFeedRuntime.FeedReceived += OnFeedReceived;
            RiftPulseDeviceFeedRuntime.FeedStatus += OnFeedStatus;
            _subscribed = true;
        }

        private void UnsubscribeFromFeed()
        {
            if (!_subscribed) return;
            RiftPulseDeviceFeedRuntime.FeedReceived -= OnFeedReceived;
            RiftPulseDeviceFeedRuntime.FeedStatus -= OnFeedStatus;
            _subscribed = false;
        }

        private void OnFeedReceived(string json) => RiftPulseChatPanel.AcceptFeed(json);
        private void OnFeedStatus(string status) => RiftPulseChatPanel.AcceptFeedStatus(status);

        public void Shutdown()
        {
            UnsubscribeFromFeed();
            if (_initialized)
            {
                RiftPulseChatPanel.Shutdown();
                _initialized = false;
            }
            RiftPulseChatColorPicker.Shutdown();
        }

        public void OpenSettings()
        {
            Initialize();
            RiftPulseFlowCoordinator.ShowChatPanelSettings();
        }

        public void OpenPanel()
        {
            Initialize();
            if (Enabled) RiftPulseChatPanel.Show();
        }

        public void Recenter()
        {
            Initialize();
            if (Enabled) RiftPulseChatPanel.RequestReposition();
        }

        public bool GetFeature(string feature) => RiftPulseChatPanelPreferences.GetFeature(feature);
        public void SetFeature(string feature, bool value) => RiftPulseChatPanelPreferences.SetFeature(feature, value);
        public void SetX(float value) => RiftPulseChatPanelPreferences.SetX(value);
        public void SetY(float value) => RiftPulseChatPanelPreferences.SetY(value);
        public void SetZ(float value) => RiftPulseChatPanelPreferences.SetZ(value);
        public void SetWidth(float value) => RiftPulseChatPanelPreferences.SetWidth(value);
        public void SetHeight(float value) => RiftPulseChatPanelPreferences.SetHeight(value);
        public void SetRotationX(float value) => RiftPulseChatPanelPreferences.SetRotationX(value);
        public void SetRotationY(float value) => RiftPulseChatPanelPreferences.SetRotationY(value);
        public void SetRotationZ(float value) => RiftPulseChatPanelPreferences.SetRotationZ(value);
        public void SetTextSize(float value) => RiftPulseChatPanelPreferences.SetTextSize(value);
        public void SetPadding(float value) => RiftPulseChatPanelPreferences.SetPadding(value);
        public void SetTwitchR(float value) => RiftPulseChatPanelPreferences.SetTwitchR(value);
        public void SetTwitchG(float value) => RiftPulseChatPanelPreferences.SetTwitchG(value);
        public void SetTwitchB(float value) => RiftPulseChatPanelPreferences.SetTwitchB(value);
        public void SetTikTokR(float value) => RiftPulseChatPanelPreferences.SetTikTokR(value);
        public void SetTikTokG(float value) => RiftPulseChatPanelPreferences.SetTikTokG(value);
        public void SetTikTokB(float value) => RiftPulseChatPanelPreferences.SetTikTokB(value);
        public void SetYouTubeR(float value) => RiftPulseChatPanelPreferences.SetYouTubeR(value);
        public void SetYouTubeG(float value) => RiftPulseChatPanelPreferences.SetYouTubeG(value);
        public void SetYouTubeB(float value) => RiftPulseChatPanelPreferences.SetYouTubeB(value);
        public void ToggleNameColorMode() => RiftPulseChatPanelPreferences.ToggleNameColorMode();
        public void ToggleReverseChatOrder() => RiftPulseChatPanelPreferences.ToggleReverseChatOrder();
        public void TogglePlatformOriginColor() => RiftPulseChatPanelPreferences.TogglePlatformOriginColor();
        public void BeginSettingsEdit() => RiftPulseChatPanelPreferences.BeginSettingsEdit();
        public void EndSettingsEdit() => RiftPulseChatPanelPreferences.EndSettingsEdit();
        public void SelectSettingsProfile(bool gameplay) => RiftPulseChatPanelPreferences.SelectSettingsProfile(gameplay);
        public void ApplyEnabledState() => RiftPulseChatPanelPreferences.ApplyEnabledState();
        public void ApplyPreferences() => RiftPulseChatPanel.ApplyPreferences();
        public void ReapplyLastFeed() => RiftPulseChatPanel.Instance?.ReapplyLastFeed();
        public void ShowColorPicker(string target) => RiftPulseChatColorPicker.Show(target);
        public TMP_FontAsset? ResolvePanelFont() => RiftPulseChatPanel.ResolvePanelFont();
    }
}
