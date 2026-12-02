using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;

namespace RiftPulse.Pcvr
{
    [ViewDefinition("RiftPulse.Pcvr.pairing.bsml")]
    public sealed class RiftPulsePairingViewController : BSMLAutomaticViewController
    {
        private const string ApiBase = "https://app.riftpulse.me/api/v1";
        private const string GameVersion = "1.40.8_7379";
        private const string ModVersion = "0.4.10";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        private bool _connecting;

        public string PairingCode { get; private set; } = "-----";
        public string StatusText { get; private set; } = "Connect your Beat Saber installation to your RiftPulse account.";
        public string AccountPlanStatus { get; private set; } = "ACCOUNT PLAN: CHECKING";
        public string ChatToggleLabel { get; private set; } = "CHAT MODULE: OFF (UI PREVIEW)";
        public string BsrToggleLabel { get; private set; } = "BSR MODULE: OFF (UI PREVIEW)";
        public string AudioToggleLabel { get; private set; } = "TTS / SOUND ALERTS: OFF";
        public string ModulePreviewStatus { get; private set; } = "";

        // BSML does not interpolate {property} placeholders in ordinary text/button
        // attributes. Bind concrete components and update their text after parsing.
        [UIComponent("pairingCodeText")]
        private TextMeshProUGUI _pairingCodeText = null!;

        [UIComponent("statusText")]
        private TextMeshProUGUI _statusText = null!;

        [UIComponent("accountPlanStatusText")]
        private TextMeshProUGUI _accountPlanStatusText = null!;

        [UIComponent("connectButton")]
        private Button _connectButton = null!;

        [UIComponent("premiumRefreshButton")]
        private Button _premiumRefreshButton = null!;

        [UIComponent("chatToggleButton")]
        private Button _chatToggleButton = null!;

        [UIComponent("bsrToggleButton")]
        private Button _bsrToggleButton = null!;

        [UIComponent("audioOpenButton")]
        private Button _audioOpenButton = null!;

        [UIComponent("settingsButton")]
        private Button _settingsButton = null!;

        [UIComponent("deviceLinkColumn")]
        private Transform _deviceLinkColumn = null!;

        [UIComponent("moduleHub")]
        private Transform _moduleHub = null!;

        [UIComponent("moduleCards")]
        private Transform _moduleCards = null!;

        [UIComponent("chatModuleCard")]
        private Transform _chatModuleCard = null!;

        [UIComponent("bsrModuleCard")]
        private Transform _bsrModuleCard = null!;

        [UIComponent("audioModuleCard")]
        private Transform _audioModuleCard = null!;

        [UIComponent("mainTitleText")]
        private TextMeshProUGUI _mainTitleText = null!;

        private TextMeshProUGUI? _connectButtonText;
        private TextMeshProUGUI? _chatToggleButtonText;
        private TextMeshProUGUI? _bsrToggleButtonText;
        private TextMeshProUGUI? _audioOpenButtonText;
        private TextMeshProUGUI? _settingsButtonText;
        private bool _audioPreviewEnabled;

        [UIAction("#post-parse")]
        public void OnPostParse()
        {
            _connectButtonText = _connectButton != null
                ? _connectButton.GetComponentInChildren<TextMeshProUGUI>()
                : null;
            _chatToggleButtonText = _chatToggleButton != null
                ? _chatToggleButton.GetComponentInChildren<TextMeshProUGUI>()
                : null;
            _bsrToggleButtonText = _bsrToggleButton != null
                ? _bsrToggleButton.GetComponentInChildren<TextMeshProUGUI>()
                : null;
            if (_chatToggleButton != null) TintButton(_chatToggleButton, new Color(0.94f, 0.34f, 0.40f, 1f));
            if (_bsrToggleButton != null) TintButton(_bsrToggleButton, new Color(0.94f, 0.34f, 0.40f, 1f));
            _audioOpenButtonText = _audioOpenButton != null
                ? _audioOpenButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            _settingsButtonText = _settingsButton != null
                ? _settingsButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            if (_audioOpenButton != null) TintButton(_audioOpenButton, new Color(0.94f, 0.34f, 0.40f, 1f));
            if (_connectButton != null) TintButton(_connectButton, new Color(0.22f, 0.48f, 0.92f, 1f));
            if (_premiumRefreshButton != null) TintButton(_premiumRefreshButton, new Color(0.22f, 0.48f, 0.92f, 1f));
            if (_chatToggleButton != null) TintButton(_chatToggleButton, new Color(0.94f, 0.34f, 0.40f, 1f));
            if (_bsrToggleButton != null) TintButton(_bsrToggleButton, new Color(0.94f, 0.34f, 0.40f, 1f));
            if (_audioOpenButtonText != null) StyleOutlinedButtonText(_audioOpenButtonText);
            if (_connectButtonText != null) StyleOutlinedButtonText(_connectButtonText);
            if (_premiumRefreshButton != null)
            {
                var refreshText = _premiumRefreshButton.GetComponentInChildren<TextMeshProUGUI>();
                if (refreshText != null) StyleOutlinedButtonText(refreshText);
            }
            if (_chatToggleButtonText != null) StyleOutlinedButtonText(_chatToggleButtonText);
            if (_bsrToggleButtonText != null) StyleOutlinedButtonText(_bsrToggleButtonText);

            if (_connectButton == null || _premiumRefreshButton == null || _pairingCodeText == null || _statusText == null ||
                _accountPlanStatusText == null || _connectButtonText == null || _mainTitleText == null ||
                _chatToggleButtonText == null || _bsrToggleButtonText == null || _audioOpenButtonText == null || _settingsButtonText == null)
            {
                StatusText = "A RiftPulse menu control could not initialize. Reinstall the PCVR package and check the BSML dependency.";
            }

            SetColumnLayout(_deviceLinkColumn, 30f, 27f, 0.8f);
            SetColumnLayout(_moduleHub, 90f, 84f, 2.2f);
            if (_moduleCards != null)
            {
                var cardsLayout = _moduleCards.GetComponent<LayoutElement>();
                if (cardsLayout == null) cardsLayout = _moduleCards.gameObject.AddComponent<LayoutElement>();
                cardsLayout.minWidth = 80f;
                cardsLayout.preferredWidth = 84f;
                cardsLayout.flexibleWidth = 1f;
                cardsLayout.flexibleHeight = 0f;
            }
            SetColumnLayout(_chatModuleCard, 27f, 24f, 1f);
            SetColumnLayout(_bsrModuleCard, 27f, 24f, 1f);
            SetColumnLayout(_audioModuleCard, 27f, 24f, 1f);
            TintDarkPanel(_deviceLinkColumn);
            TintDarkPanel(_moduleHub);

            if (_mainTitleText != null)
            {
                var titleLayout = _mainTitleText.GetComponent<LayoutElement>();
                if (titleLayout == null) titleLayout = _mainTitleText.gameObject.AddComponent<LayoutElement>();
                titleLayout.minWidth = 45f;
                titleLayout.preferredWidth = 58f;
                titleLayout.flexibleWidth = 1f;
                _mainTitleText.alignment = TextAlignmentOptions.Center;
            }
            if (_settingsButton != null)
            {
                var settingsLayout = _settingsButton.GetComponent<LayoutElement>();
                if (settingsLayout == null) settingsLayout = _settingsButton.gameObject.AddComponent<LayoutElement>();
                settingsLayout.minWidth = 18f;
                settingsLayout.preferredWidth = 20f;
                settingsLayout.flexibleWidth = 0f;
                settingsLayout.minHeight = 6.5f;
                settingsLayout.preferredHeight = 6.5f;
            }
            if (_connectButton != null)
            {
                var connectLayout = _connectButton.GetComponent<LayoutElement>();
                if (connectLayout == null) connectLayout = _connectButton.gameObject.AddComponent<LayoutElement>();
                connectLayout.minHeight = 7.0f;
                connectLayout.preferredHeight = 7.0f;
            }
            if (_chatToggleButton != null)
            {
            }

            RefreshUi();
            _ = ResumeDevicePairing();
        }

        private static void SetColumnLayout(Transform column, float preferredWidth, float minimumWidth, float flexibleWidth)
        {
            if (column == null) return;
            var layout = column.GetComponent<LayoutElement>();
            if (layout == null) layout = column.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = minimumWidth;
            layout.preferredWidth = preferredWidth;
            layout.flexibleWidth = flexibleWidth;
            layout.flexibleHeight = 1f;
        }

        private static void TintDarkPanel(Transform panel)
        {
            if (panel == null) return;
            var image = panel.GetComponent<Image>();
            if (image != null)
                image.color = new Color(0.008f, 0.018f, 0.036f, 0.66f);
        }

        private static void TintButton(Button button, Color color)
        {
            var image = button.GetComponent<Image>();
            if (image != null) image.color = color;
            var childImage = button.GetComponentInChildren<Image>(true);
            if (childImage != null) childImage.color = color;
        }

        private static void StyleOutlinedButtonText(TextMeshProUGUI label)
        {
            label.color = Color.black;
            label.outlineColor = Color.white;
            label.outlineWidth = 0.18f;
            label.fontStyle |= FontStyles.Bold;
        }

        private async Task ResumeDevicePairing()
        {
            try
            {
                var credential = LoadOrCreateDeviceCredential();
                var deviceId = LoadOrCreateDeviceId();
                var body = "{\"deviceId\":\"" + deviceId + "\",\"deviceCredential\":\"" + credential + "\"}";
                using (var request = new HttpRequestMessage(HttpMethod.Post, ApiBase + "/pairing/resume"))
                {
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (var response = await Http.SendAsync(request))
                    {
                        if (response.IsSuccessStatusCode)
                        {
                            var payload = await response.Content.ReadAsStringAsync();
                            var state = Regex.Match(payload, "\"status\"\\s*:\\s*\"([a-z_]+)\"");
                            if (state.Success && state.Groups[1].Value == "claimed")
                            {
                                _hasPairedThisSession = true;
                                PairingCode = "LINKED";
                                StatusText = "Saved device link restored.";
                                RefreshUi();
                                await LoadAccountModuleSettings();
                                return;
                            }
                        }
                    }
                }
            }
            catch (Exception) { /* Keep startup resilient; the saved device credential is still available. */ }
            await LoadAccountModuleSettings();
        }

        private static string CompactStatus(string value, int maxLength)
        {
            var compact = Regex.Replace(value ?? string.Empty, @"\s+", " ").Trim();
            if (compact.Length <= maxLength) return compact;
            return compact.Substring(0, Math.Max(0, maxLength - 3)).TrimEnd() + "...";
        }

        private void RefreshUi()
        {
            if (_pairingCodeText != null) _pairingCodeText.text = PairingCode;
            if (_connectButtonText != null)
                _connectButtonText.text = _connecting ? "CONNECTING..." :
                    (_hasPairedThisSession ? "DISCONNECT" : "GENERATE PAIRING CODE");
            if (_mainTitleText != null)
                _mainTitleText.text = AccountPlanStatus.IndexOf("PREMIUM", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "RIFTPULSE  /  PREMIUM" : "RIFTPULSE";
            if (_audioOpenButtonText != null) _audioOpenButtonText.text = "CONFIGURE";
            if (_chatToggleButtonText != null) _chatToggleButtonText.text = "CONFIGURE";
            if (_bsrToggleButtonText != null) _bsrToggleButtonText.text = "CONFIGURE";
            var visibleStatus = string.IsNullOrWhiteSpace(ModulePreviewStatus)
                ? StatusText : ModulePreviewStatus;
            if (_statusText != null) _statusText.text = CompactStatus(visibleStatus, 38);
            if (_accountPlanStatusText != null) _accountPlanStatusText.text = AccountPlanStatus;
            if (_chatToggleButtonText != null) _chatToggleButtonText.text = "CONFIGURE";
            if (_bsrToggleButtonText != null) _bsrToggleButtonText.text = "CONFIGURE";
            if (_audioOpenButtonText != null) _audioOpenButtonText.text = "CONFIGURE";
            if (_chatToggleButton != null) _chatToggleButton.interactable = _hasPairedThisSession;
            if (_bsrToggleButton != null) _bsrToggleButton.interactable = _hasPairedThisSession;
            if (_audioOpenButton != null) _audioOpenButton.interactable = _hasPairedThisSession;
            if (_connectButton != null) _connectButton.interactable = !_connecting;
        }

        internal void SetAccountPlanStatus(string status)
        {
            AccountPlanStatus = CompactStatus(status, 40);
            if (_accountPlanStatusText != null) _accountPlanStatusText.text = AccountPlanStatus;
            if (_mainTitleText != null) _mainTitleText.text = AccountPlanStatus.IndexOf("PREMIUM", StringComparison.OrdinalIgnoreCase) >= 0 ? "RIFTPULSE  /  PREMIUM" : "RIFTPULSE";
        }

        private bool _hasPairedThisSession;
        private bool _moduleSettingsPollInFlight;
        private float _nextModuleSettingsPollAt;
        private bool _chatPreviewEnabled = true;
        private bool _bsrPreviewEnabled = true;

        public RiftPulsePairingViewController()
        {
            LoadModulePreviewSettings();
            ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON" : "CHAT MODULE: OFF";
            BsrToggleLabel = _bsrPreviewEnabled ? "SONG REQUEST" : "SONG REQUEST DISABLED";
            AudioToggleLabel = _audioPreviewEnabled ? "TTS / SOUND ALERTS" : "TTS / SOUND ALERTS DISABLED";
        }

        private static string SettingsPath
        {
            get
            {
                return RiftPulsePcvrPaths.GetPath("pcvr-module-preview-settings.txt");
            }
        }

        private void LoadModulePreviewSettings()
        {
            RiftPulsePcvrConfigStore.EnsureLoaded();
            var saved = RiftPulsePcvrConfigStore.Data.modules;
            if (!saved.initialized) return;
            _chatPreviewEnabled = saved.chat;
            _bsrPreviewEnabled = saved.bsr;
            _audioPreviewEnabled = saved.audio;
        }

        private void SaveModulePreviewSettings()
        {
            try
            {
                RiftPulsePcvrConfigStore.SaveModules(_chatPreviewEnabled, _bsrPreviewEnabled, _audioPreviewEnabled);
            }
            catch (Exception)
            {
                ModulePreviewStatus = "Could not save module settings in UserData/RiftPulse/config.json. Check folder permissions.";
                RefreshUi();
            }
        }

        [UIAction("toggle-chat")]
        public async void ToggleChatPreview()
        {
            if (!_hasPairedThisSession)
            {
                ModulePreviewStatus = "Pair this installation using Generate Pairing Code before changing account settings.";
                RefreshUi();
                return;
            }
            _chatPreviewEnabled = !_chatPreviewEnabled;
            SaveModulePreviewSettings();
            ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON (SYNCING)" : "CHAT MODULE: OFF (SYNCING)";
            RefreshUi();
            await SaveModuleSetting("chat", _chatPreviewEnabled);
        }

        internal bool IsChatEnabled => _chatPreviewEnabled;
        internal bool IsBsrEnabled => _bsrPreviewEnabled;
        internal bool IsAudioModuleEnabled => _audioPreviewEnabled;

        internal void PollAccountSettingsIfDue()
        {
            if (!_hasPairedThisSession || _moduleSettingsPollInFlight || Time.realtimeSinceStartup < _nextModuleSettingsPollAt) return;
            _nextModuleSettingsPollAt = Time.realtimeSinceStartup + 3f;
            _ = LoadAccountModuleSettings(quiet: true);
        }

        [UIAction("toggle-bsr")]
        public async void ToggleBsrPreview()
        {
            if (!_hasPairedThisSession)
            {
                ModulePreviewStatus = "Pair this installation using Generate Pairing Code before changing account settings.";
                RefreshUi();
                return;
            }
            _bsrPreviewEnabled = !_bsrPreviewEnabled;
            SaveModulePreviewSettings();
            BsrToggleLabel = _bsrPreviewEnabled ? "BSR MODULE: ON (SYNCING)" : "BSR MODULE: OFF (SYNCING)";
            RefreshUi();
            await SaveModuleSetting("bsr-song-request", _bsrPreviewEnabled);
        }
        internal static string BsrCommand = "!BSR";
        internal static float BsrRequesterCooldownSeconds = 30f;
        internal static float BsrQueueLimit = 10f;

        internal async Task SaveBsrConfiguration()
        {
            if (!_hasPairedThisSession) { ModulePreviewStatus = "Pair this installation before changing BSR settings."; RefreshUi(); return; }
            var commandBody = Regex.Replace(BsrCommand ?? "BSR", "[^a-zA-Z0-9_-]", "");
            if (commandBody.Length > 19) commandBody = commandBody.Substring(0, 19);
            var command = commandBody.Length == 0 ? "!BSR" : "!" + commandBody;
            BsrCommand = command;
            var cooldown = Math.Max(0, Math.Min(30, (int)Math.Round(BsrRequesterCooldownSeconds)));
            var limit = Math.Max(1, Math.Min(10, (int)Math.Round(BsrQueueLimit)));
            var body = "{\"settings\":{\"command\":\""+command+"\",\"requesterCooldownSeconds\":"+cooldown+",\"queueLimit\":"+limit+"}}";
            try
            {
                using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), ApiBase + "/device/settings/modules/bsr-song-request"))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", LoadOrCreateDeviceCredential());
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (var response = await Http.SendAsync(request))
                    {
                        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("HTTP " + (int)response.StatusCode);
                    }
                }
                ModulePreviewStatus = "BSR settings saved to your RiftPulse account.";
            }
            catch (Exception) { ModulePreviewStatus = "Could not save BSR settings. Check your connection and pairing."; }
            RefreshUi();
        }
        private async Task SaveModuleSetting(string moduleKey, bool enabled)
        {
            try
            {
                var credential = LoadOrCreateDeviceCredential();
                var body = "{\"enabled\":" + (enabled ? "true" : "false") + "}";
                using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), new Uri(ApiBase + "/device/settings/modules/" + moduleKey)))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", credential);
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (var response = await Http.SendAsync(request))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            ModulePreviewStatus = "Settings sync failed (HTTP " + (int)response.StatusCode + "). Link this device to your account first.";
                            RefreshUi();
                            return;
                        }
                    }
                }
                SaveModulePreviewSettings();
                if (moduleKey == "tts-sound-alerts") RiftPulseAudioRuntime.RefreshNow();
                ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON (ACCOUNT SYNCED)" : "CHAT MODULE: OFF (ACCOUNT SYNCED)";
                BsrToggleLabel = _bsrPreviewEnabled ? "SONG REQUEST" : "SONG REQUEST DISABLED";
                AudioToggleLabel = _audioPreviewEnabled ? "TTS / SOUND ALERTS: ON" : "TTS / SOUND ALERTS: OFF";
                ModulePreviewStatus = "Module settings saved to your RiftPulse account.";
                RefreshUi();
            }
            catch (Exception)
            {
                ModulePreviewStatus = "Could not sync module settings. Check connection and confirm this installation is paired.";
                RefreshUi();
            }
        }

        private async Task LoadAccountModuleSettings(bool quiet = false)
        {
            if (_moduleSettingsPollInFlight) return;
            _moduleSettingsPollInFlight = true;
            try
            {
                var credential = LoadOrCreateDeviceCredential();
                using (var request = new HttpRequestMessage(HttpMethod.Get, ApiBase + "/device/settings/modules"))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", credential);
                    using (var response = await Http.SendAsync(request))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            var unauthorized = (int)response.StatusCode == 401;
                            if (unauthorized) _hasPairedThisSession = false;
                            if (!quiet || unauthorized)
                            {
                                ModulePreviewStatus = unauthorized
                                    ? "This PCVR device's pairing record is missing or expired. Generate a new pairing code and link this installation again."
                                    : "Module settings sync delayed (HTTP " + (int)response.StatusCode + "). Retrying automatically.";
                                RefreshUi();
                            }
                            _nextModuleSettingsPollAt = Time.realtimeSinceStartup + 3f;
                            return;
                        }

                        _hasPairedThisSession = true;
                        PairingCode = "LINKED";
                        var payload = await response.Content.ReadAsStringAsync();
                        var chatMatch = Regex.Match(payload, "\\\"chat\\\"\\s*:\\s*\\{[^}]*\\\"enabled\\\"\\s*:\\s*(true|false)", RegexOptions.Singleline);
                        var bsrMatch = Regex.Match(payload, "\\\"bsr-song-request\\\"\\s*:\\s*\\{[^}]*\\\"enabled\\\"\\s*:\\s*(true|false)", RegexOptions.Singleline);
                        var audioMatch = Regex.Match(payload, "\\\"tts-sound-alerts\\\"\\s*:\\s*\\{[^}]*\\\"enabled\\\"\\s*:\\s*(true|false)", RegexOptions.Singleline);

                        var moduleFlagsChanged = false;
                        var audioModuleChanged = false;
                        var anySettingChanged = false;
                        if (chatMatch.Success)
                        {
                            var value = chatMatch.Groups[1].Value == "true";
                            moduleFlagsChanged |= _chatPreviewEnabled != value;
                            anySettingChanged |= _chatPreviewEnabled != value;
                            _chatPreviewEnabled = value;
                        }
                        if (bsrMatch.Success)
                        {
                            var value = bsrMatch.Groups[1].Value == "true";
                            moduleFlagsChanged |= _bsrPreviewEnabled != value;
                            anySettingChanged |= _bsrPreviewEnabled != value;
                            _bsrPreviewEnabled = value;
                        }
                        if (audioMatch.Success)
                        {
                            var value = audioMatch.Groups[1].Value == "true";
                            audioModuleChanged = _audioPreviewEnabled != value;
                            moduleFlagsChanged |= audioModuleChanged;
                            anySettingChanged |= audioModuleChanged;
                            _audioPreviewEnabled = value;
                        }

                        var commandMatch = Regex.Match(payload, "\"bsr-song-request\"\\s*:\\s*\\{.*?\"settings\"\\s*:\\s*\\{.*?\"command\"\\s*:\\s*\"([^\\\"]+)\"", RegexOptions.Singleline);
                        var cooldownMatch = Regex.Match(payload, "\"requesterCooldownSeconds\"\\s*:\\s*(\\d+)");
                        var limitMatch = Regex.Match(payload, "\"queueLimit\"\\s*:\\s*(\\d+)");
                        if (commandMatch.Success)
                        {
                            var value = commandMatch.Groups[1].Value;
                            anySettingChanged |= !string.Equals(BsrCommand, value, StringComparison.Ordinal);
                            BsrCommand = value;
                        }
                        if (cooldownMatch.Success)
                        {
                            var value = Math.Max(0, Math.Min(30, int.Parse(cooldownMatch.Groups[1].Value)));
                            anySettingChanged |= Math.Abs(BsrRequesterCooldownSeconds - value) > 0.01f;
                            BsrRequesterCooldownSeconds = value;
                        }
                        if (limitMatch.Success)
                        {
                            var value = Math.Max(1, Math.Min(10, int.Parse(limitMatch.Groups[1].Value)));
                            anySettingChanged |= Math.Abs(BsrQueueLimit - value) > 0.01f;
                            BsrQueueLimit = value;
                        }

                        if (moduleFlagsChanged) SaveModulePreviewSettings();
                        if (audioModuleChanged) RiftPulseAudioRuntime.RefreshNow();
                        if (!quiet || anySettingChanged)
                        {
                            ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON (ACCOUNT SYNCED)" : "CHAT MODULE: OFF (ACCOUNT SYNCED)";
                            BsrToggleLabel = _bsrPreviewEnabled ? "SONG REQUEST" : "SONG REQUEST DISABLED";
                            AudioToggleLabel = _audioPreviewEnabled ? "TTS / SOUND ALERTS" : "TTS / SOUND ALERTS DISABLED";
                            ModulePreviewStatus = "Module settings synced. Website changes refresh in the game automatically.";
                            RefreshUi();
                        }
                        _nextModuleSettingsPollAt = Time.realtimeSinceStartup + 3f;
                    }
                }
            }
            catch (Exception exception)
            {
                if (!quiet)
                {
                    ModulePreviewStatus = "Could not sync module settings: " + CompactStatus(exception.Message, 72);
                    RefreshUi();
                }
                _nextModuleSettingsPollAt = Time.realtimeSinceStartup + 3f;
            }
            finally
            {
                _moduleSettingsPollInFlight = false;
            }
        }

        [UIAction("connect-click")]
        public async void ConnectClicked()
        {
            if (_connecting) return;
            if (_hasPairedThisSession) { await DisconnectDeviceAsync(); return; }
            _connecting = true;
            ModulePreviewStatus = string.Empty;
            PairingCode = "ï¿½ï¿½ï¿½ï¿½ï¿½";
            StatusText = "Generating a secure pairing code...";
            RefreshUi();

            try
            {
                var code = GenerateFiveDigitCode();
                var deviceId = LoadOrCreateDeviceId();
                var deviceCredential = LoadOrCreateDeviceCredential();
                PairingCode = code;
                StatusText = "Registering code with RiftPulse...";
                RefreshUi();

                var body = "{\"code\":\"" + code + "\",\"deviceCredential\":\"" + deviceCredential + "\",\"deviceId\":\"" + deviceId +
                    "\",\"platform\":\"pcvr\",\"gameVersion\":\"" + GameVersion +
                    "\",\"modVersion\":\"" + ModVersion + "\"}";
                using (var request = new HttpRequestMessage(HttpMethod.Post, ApiBase + "/pairing/challenges"))
                {
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (var response = await Http.SendAsync(request))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            StatusText = "Could not register the code (HTTP " + (int)response.StatusCode + "). Try again.";
                            RefreshUi();
                            return;
                        }
                        var responseText = await response.Content.ReadAsStringAsync();
                        var match = Regex.Match(responseText, "\"challengeId\"\\s*:\\s*\"([0-9a-fA-F-]{36})\"");
                        if (!match.Success)
                        {
                            StatusText = "RiftPulse returned an invalid pairing response. Try again.";
                            RefreshUi();
                            return;
                        }
                        await PollPairingStatus(match.Groups[1].Value);
                    }
                }
            }
            catch (TaskCanceledException)
            {
                StatusText = "RiftPulse request timed out. Check your connection and try again.";
                RefreshUi();
            }
            catch (Exception)
            {
                StatusText = "Could not reach RiftPulse. Check your connection and try again.";
                RefreshUi();
            }
            finally
            {
                _connecting = false;
            }
        }

        private async Task PollPairingStatus(string challengeId)
        {
            StatusText = "Code registered. Enter it on the RiftPulse website to link this installation.";
            RefreshUi();
            var expiresAt = DateTime.UtcNow.AddMinutes(5);
            while (DateTime.UtcNow < expiresAt)
            {
                await Task.Delay(1500);
                using (var response = await Http.GetAsync(ApiBase + "/pairing/challenges/" + challengeId))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        StatusText = "Pairing status could not be checked (HTTP " + (int)response.StatusCode + ").";
                        RefreshUi();
                        return;
                    }
                    var payload = await response.Content.ReadAsStringAsync();
                    var statusMatch = Regex.Match(payload, "\"status\"\\s*:\\s*\"([a-z_]+)\"");
                    if (!statusMatch.Success) continue;
                    var status = statusMatch.Groups[1].Value;
                    if (status == "claimed")
                    {
                        _hasPairedThisSession = true;
                        PairingCode = "LINKED";
                        StatusText = "RiftPulse account linked. Device pairing succeeded.";
                        RefreshUi();
                        await LoadAccountModuleSettings();
                        return;
                    }
                    if (status == "expired" || status == "revoked")
                    {
                        StatusText = "This pairing code expired. Press Generate Pairing Code to generate another.";
                        RefreshUi();
                        return;
                    }
                }
            }
            StatusText = "Pairing timed out. Press Generate Pairing Code to try again.";
            RefreshUi();
        }

        internal static string DeviceCredential => LoadOrCreateDeviceCredential();

        private async Task DisconnectDeviceAsync()
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Post, ApiBase + "/device/disconnect"))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                        "Bearer", LoadOrCreateDeviceCredential());
                    request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                    using (var response = await Http.SendAsync(request))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            StatusText = "Disconnect failed (HTTP " + (int)response.StatusCode + "). Try again.";
                            RefreshUi();
                            return;
                        }
                    }
                }
                foreach (var fileName in new[] { "pcvr-device-id.txt", "pcvr-device-credential.bin" })
                {
                    var path = RiftPulsePcvrPaths.GetPath(fileName);
                    if (File.Exists(path)) File.Delete(path);
                }
                _hasPairedThisSession = false;
                _connecting = false;
                PairingCode = "-----";
                StatusText = "Disconnected. Generate a new pairing code to link again.";
                ModulePreviewStatus = "";
                RefreshUi();
            }
            catch (Exception)
            {
                StatusText = "Could not disconnect this installation. Check the connection and try again.";
                RefreshUi();
            }
        }

        [UIAction("refresh-premium")]
        public void RefreshPremiumStatus()
        {
            RiftPulseAudioRuntime.RefreshNow();
            ModulePreviewStatus = "Refreshing your account plan and RiftPulse Premium status...";
            RefreshUi();
        }

        [UIAction("open-module-settings")]
        public void OpenModuleSettings()
        {
            RiftPulseFlowCoordinator.ShowModuleSettings();
        }

        [UIAction("open-audio-settings")]
        public void OpenAudioSettings()
        {
            RiftPulseFlowCoordinator.ShowAudioSettings();
        }

        [UIAction("toggle-audio-module")]
        public async void ToggleAudioModulePreview()
        {
            if (!_hasPairedThisSession)
            {
                ModulePreviewStatus = "Pair this installation before changing module settings.";
                RefreshUi();
                return;
            }
            _audioPreviewEnabled = !_audioPreviewEnabled;
            AudioToggleLabel = _audioPreviewEnabled ? "TTS / SOUND ALERTS: ON" : "TTS / SOUND ALERTS: OFF";
            SaveModulePreviewSettings();
            RefreshUi();
            await SaveModuleSetting("tts-sound-alerts", _audioPreviewEnabled);
        }

        [UIAction("open-twitch-color-picker")]
        public void OpenTwitchColorPicker() => RiftPulseChatColorPicker.Show("twitch");

        [UIAction("open-tiktok-color-picker")]
        public void OpenTikTokColorPicker() => RiftPulseChatColorPicker.Show("tiktok");

        [UIAction("open-youtube-color-picker")]
        public void OpenYouTubeColorPicker() => RiftPulseChatColorPicker.Show("youtube");

        [UIAction("move-chat-panel")]
        public void MoveChatPanel()
        {
            RiftPulseChatPanel.RequestReposition();
            ModulePreviewStatus = "Chat panel re-centered in front of you. Fine-tune it in Display Settings.";
            RefreshUi();
        }
        [UIAction("open-bsr-settings")]
        public void OpenBsrSettings() { RiftPulseFlowCoordinator.ShowBsrSettings(); }

        [UIAction("open-bsr-panel")]
        public void OpenBsrPanel()
        {
            RiftPulseSongRequestPanel.Initialize();
            RiftPulseSongRequestPanel.Show();
            ModulePreviewStatus = "Song request queue opened. Select a request to approve or remove it.";
            RefreshUi();
        }
        [UIAction("recenter-bsr-panel")]
        public void RecenterBsrPanel()
        {
            RiftPulseSongRequestPanel.Recenter();
            ModulePreviewStatus = "Song request panel re-centered in front of you.";
            RefreshUi();
        }

        [UIAction("open-chat-settings")]
        public void OpenChatPanelSettings()
        {
            RiftPulseFlowCoordinator.ShowChatPanelSettings();
        }

        [UIAction("open-chat-module-settings")]
        public void OpenChatModuleSettings()
        {
            RiftPulseFlowCoordinator.ShowChatModuleSettings();
        }

        private static string LoadOrCreateDeviceId()
        {
            var path = RiftPulsePcvrPaths.GetPath("pcvr-device-id.txt");
            if (File.Exists(path))
            {
                var existing = File.ReadAllText(path).Trim();
                if (Guid.TryParse(existing, out var parsed)) return parsed.ToString();
            }
            var created = Guid.NewGuid().ToString();
            File.WriteAllText(path, created);
            return created;
        }

        private static string LoadOrCreateDeviceCredential()
        {
            var path = RiftPulsePcvrPaths.GetPath("pcvr-device-credential.bin");
            if (File.Exists(path))
            {
                var protectedBytes = File.ReadAllBytes(path);
                var plainBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                return BitConverter.ToString(plainBytes).Replace("-", "").ToLowerInvariant();
            }
            var credentialBytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(credentialBytes);
            var protectedCredential = ProtectedData.Protect(credentialBytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path, protectedCredential);
            return BitConverter.ToString(credentialBytes).Replace("-", "").ToLowerInvariant();
        }

        private static string GenerateFiveDigitCode()
        {
            using (var rng = RandomNumberGenerator.Create())
            {
                var bytes = new byte[4];
                rng.GetBytes(bytes);
                var value = BitConverter.ToUInt32(bytes, 0) % 90000 + 10000;
                return value.ToString();
            }
        }
    }


    internal static class RiftPulseSettingsLayout
    {
        internal static void Apply(Transform root)
        {
            if (root == null) return;
            var rootRect = root as RectTransform;
            if (rootRect == null) return;

            var group = root.GetComponent<VerticalLayoutGroup>();
            if (group != null)
            {
                group.spacing = 2.0f;
                group.childControlWidth = true;
                group.childForceExpandWidth = true;
                group.childControlHeight = true;
                group.childForceExpandHeight = false;
            }

            var rootLayout = root.GetComponent<LayoutElement>();
            if (rootLayout == null) rootLayout = root.gameObject.AddComponent<LayoutElement>();
            rootLayout.minWidth = 112f;
            rootLayout.preferredWidth = 116f;
            rootLayout.flexibleWidth = 1f;
            rootLayout.flexibleHeight = 0f;

            var scroll = root.GetComponentInParent<ScrollRect>();
            if (scroll == null)
                scroll = CreateScrollViewport(root, rootRect);

            if (scroll != null)
            {
                scroll.horizontal = false;
                scroll.vertical = true;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.inertia = true;
                scroll.scrollSensitivity = 26f;

                var viewport = scroll.viewport != null ? scroll.viewport : scroll.transform as RectTransform;
                if (viewport != null)
                {
                    scroll.viewport = viewport;
                    var viewportImage = viewport.GetComponent<Image>();
                    if (viewportImage == null) viewportImage = viewport.gameObject.AddComponent<Image>();
                    var viewportMask = viewport.GetComponent<Mask>();
                    if (viewportMask == null) viewportMask = viewport.gameObject.AddComponent<Mask>();
                    viewportMask.showMaskGraphic = true;
                    var rootImage = root.GetComponent<Image>();
                    if (rootImage != null)
                    {
                        viewportImage.sprite = rootImage.sprite;
                        viewportImage.type = rootImage.type;
                        viewportImage.color = rootImage.color;
                        rootImage.enabled = false;
                    }
                    if (viewportImage.sprite == null)
                        viewportImage.color = new Color(0.008f, 0.018f, 0.036f, 0.66f);
                    viewportImage.raycastTarget = true;
                }

                var content = scroll.content != null ? scroll.content : rootRect;
                scroll.content = content;
                var contentGroup = content.GetComponent<VerticalLayoutGroup>();
                if (contentGroup == null) contentGroup = content.gameObject.AddComponent<VerticalLayoutGroup>();
                contentGroup.childControlWidth = true;
                contentGroup.childForceExpandWidth = true;
                contentGroup.childControlHeight = true;
                contentGroup.childForceExpandHeight = false;
                var contentFitter = content.GetComponent<ContentSizeFitter>();
                if (contentFitter == null) contentFitter = content.gameObject.AddComponent<ContentSizeFitter>();
                contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                content.anchorMin = new Vector2(0f, 1f);
                content.anchorMax = new Vector2(1f, 1f);
                content.pivot = new Vector2(0.5f, 1f);
                content.anchoredPosition = Vector2.zero;
                content.sizeDelta = Vector2.zero;
            }

            foreach (Transform child in root)
            {
                var name = child.name ?? "";
                if (name.IndexOf("slider", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("string", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var layout = child.GetComponent<LayoutElement>();
                    if (layout == null) layout = child.gameObject.AddComponent<LayoutElement>();
                    layout.minHeight = 7.5f;
                    layout.preferredHeight = 7.5f;
                    layout.flexibleHeight = 0f;
                    layout.minWidth = 112f;
                    layout.flexibleWidth = 1f;
                    foreach (var label in child.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        label.enableAutoSizing = true;
                        label.fontSizeMin = 1.8f;
                        label.fontSizeMax = 2.8f;
                    }
                }
            }

            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                var buttonLayout = button.GetComponent<LayoutElement>();
                if (buttonLayout == null) buttonLayout = button.gameObject.AddComponent<LayoutElement>();
                if (buttonLayout.preferredHeight <= 0f) buttonLayout.preferredHeight = 6.5f;
                buttonLayout.minHeight = Mathf.Max(buttonLayout.minHeight, 5.5f);
                buttonLayout.flexibleHeight = 0f;
                var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label == null) continue;
                label.alignment = TextAlignmentOptions.Center;
                label.enableAutoSizing = true;
                label.fontSizeMin = 1.8f;
                label.fontSizeMax = 3.1f;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
            if (scroll != null && scroll.content != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        }

        private static ScrollRect CreateScrollViewport(Transform root, RectTransform rootRect)
        {
            var parent = root.parent as RectTransform;
            if (parent == null) return null;

            var viewportObject = new GameObject(
                "RiftPulse Settings Scroll Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            var viewport = viewportObject.GetComponent<RectTransform>();
            viewport.SetParent(parent, false);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = Vector2.zero;

            var viewportImage = viewportObject.GetComponent<Image>();
            var panelImage = root.GetComponent<Image>();
            if (panelImage != null)
            {
                viewportImage.sprite = panelImage.sprite;
                viewportImage.type = panelImage.type;
                viewportImage.color = panelImage.color;
                panelImage.enabled = false;
            }
            else viewportImage.color = new Color(0.008f, 0.018f, 0.036f, 0.66f);
            viewportImage.raycastTarget = true;
            viewportObject.GetComponent<Mask>().showMaskGraphic = true;

            var contentObject = new GameObject(
                "RiftPulse Settings Scroll Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var content = contentObject.GetComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var contentGroup = contentObject.GetComponent<VerticalLayoutGroup>();
            contentGroup.childControlWidth = true;
            contentGroup.childForceExpandWidth = true;
            contentGroup.childControlHeight = true;
            contentGroup.childForceExpandHeight = false;
            contentGroup.spacing = 0f;
            var fitter = contentObject.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            rootRect.SetParent(content, false);
            rootRect.anchorMin = new Vector2(0f, 1f);
            rootRect.anchorMax = new Vector2(1f, 1f);
            rootRect.pivot = new Vector2(0.5f, 1f);
            rootRect.anchoredPosition = Vector2.zero;
            rootRect.sizeDelta = Vector2.zero;

            var viewportLayout = viewportObject.GetComponent<LayoutElement>();
            if (viewportLayout == null) viewportLayout = viewportObject.AddComponent<LayoutElement>();
            viewportLayout.minHeight = 72f;
            viewportLayout.flexibleHeight = 1f;

            var scroll = viewportObject.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 26f;
            return scroll;
        }
    }[ViewDefinition("RiftPulse.Pcvr.chatsettings.bsml")]
    public sealed class RiftPulseChatSettingsViewController : BSMLAutomaticViewController
    {
        [UIComponent("chatSettingsRoot")]
        private Transform _settingsRoot = null!;

        [UIComponent("chatProfileLabel")]
        private TextMeshProUGUI _chatProfileLabel = null!;

        [UIComponent("nameColorModeButton")]
        private Button _nameColorModeButton = null!;
        private TextMeshProUGUI? _nameColorModeButtonText;

        [UIAction("#post-parse")]
        public void OnPostParse()
        {
            RiftPulseSettingsLayout.Apply(_settingsRoot);
            RefreshProfileLabel();
            _nameColorModeButtonText = _nameColorModeButton != null ? _nameColorModeButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            RefreshNameColorModeLabel();
        }

        private void RefreshProfileLabel()
        {
            if (_chatProfileLabel != null)
                _chatProfileLabel.text = RiftPulseChatPanelPreferences.EditingGameplayProfile
                    ? "EDITING: IN-GAME PROFILE" : "EDITING: LOBBY PROFILE";
        }

        private void RefreshNameColorModeLabel()
        {
            if (_nameColorModeButtonText != null)
                _nameColorModeButtonText.text = "NAME COLORS: " + RiftPulseChatPanelPreferences.NameColorModeLabel;
        }

        private void SelectProfile(bool gameplay)
        {
            RiftPulseChatPanelPreferences.SelectSettingsProfile(gameplay);
            RefreshProfileLabel();
            NotifyPropertyChanged(nameof(PanelX));
            NotifyPropertyChanged(nameof(PanelY));
            NotifyPropertyChanged(nameof(PanelZ));
            NotifyPropertyChanged(nameof(PanelRotationX));
            NotifyPropertyChanged(nameof(PanelRotationY));
            NotifyPropertyChanged(nameof(PanelRotationZ));
            NotifyPropertyChanged(nameof(PanelWidth));
            NotifyPropertyChanged(nameof(PanelHeight));
        }

        [UIAction("edit-lobby-profile")]
        public void EditLobbyProfile() => SelectProfile(false);

        [UIAction("edit-game-profile")]
        public void EditGameProfile() => SelectProfile(true);

        [UIValue("panel-x")]
        public float PanelX
        {
            get => RiftPulseChatPanelPreferences.X;
            set => RiftPulseChatPanelPreferences.SetX(value);
        }

        [UIValue("panel-y")]
        public float PanelY
        {
            get => RiftPulseChatPanelPreferences.Y;
            set => RiftPulseChatPanelPreferences.SetY(value);
        }

        [UIValue("panel-z")]
        public float PanelZ
        {
            get => RiftPulseChatPanelPreferences.Z;
            set => RiftPulseChatPanelPreferences.SetZ(value);
        }

        [UIValue("chat-panel-rotation-x")]
        public float PanelRotationX { get => RiftPulseChatPanelPreferences.RotationX; set => RiftPulseChatPanelPreferences.SetRotationX(value); }
        [UIValue("chat-panel-rotation-y")]
        public float PanelRotationY { get => RiftPulseChatPanelPreferences.RotationY; set => RiftPulseChatPanelPreferences.SetRotationY(value); }
        [UIValue("chat-panel-rotation-z")]
        public float PanelRotationZ { get => RiftPulseChatPanelPreferences.RotationZ; set => RiftPulseChatPanelPreferences.SetRotationZ(value); }

        [UIValue("panel-width")]
        public float PanelWidth
        {
            get => RiftPulseChatPanelPreferences.Width;
            set => RiftPulseChatPanelPreferences.SetWidth(value);
        }

        [UIValue("panel-height")]
        public float PanelHeight
        {
            get => RiftPulseChatPanelPreferences.Height;
            set => RiftPulseChatPanelPreferences.SetHeight(value);
        }

        [UIValue("panel-text-size")]
        public float PanelTextSize
        {
            get => RiftPulseChatPanelPreferences.TextSize;
            set => RiftPulseChatPanelPreferences.SetTextSize(value);
        }

        [UIValue("panel-padding")]
        public float PanelPadding
        {
            get => RiftPulseChatPanelPreferences.Padding;
            set => RiftPulseChatPanelPreferences.SetPadding(value);
        }

        [UIValue("twitch-red")]
        public float TwitchRed { get => RiftPulseChatPanelPreferences.TwitchColor.r; set => RiftPulseChatPanelPreferences.SetTwitchR(value); }
        [UIValue("twitch-green")]
        public float TwitchGreen { get => RiftPulseChatPanelPreferences.TwitchColor.g; set => RiftPulseChatPanelPreferences.SetTwitchG(value); }
        [UIValue("twitch-blue")]
        public float TwitchBlue { get => RiftPulseChatPanelPreferences.TwitchColor.b; set => RiftPulseChatPanelPreferences.SetTwitchB(value); }
        [UIValue("tiktok-red")]
        public float TikTokRed { get => RiftPulseChatPanelPreferences.TikTokColor.r; set => RiftPulseChatPanelPreferences.SetTikTokR(value); }
        [UIValue("tiktok-green")]
        public float TikTokGreen { get => RiftPulseChatPanelPreferences.TikTokColor.g; set => RiftPulseChatPanelPreferences.SetTikTokG(value); }
        [UIValue("tiktok-blue")]
        public float TikTokBlue { get => RiftPulseChatPanelPreferences.TikTokColor.b; set => RiftPulseChatPanelPreferences.SetTikTokB(value); }
        [UIValue("youtube-red")]
        public float YouTubeRed { get => RiftPulseChatPanelPreferences.YouTubeColor.r; set => RiftPulseChatPanelPreferences.SetYouTubeR(value); }
        [UIValue("youtube-green")]
        public float YouTubeGreen { get => RiftPulseChatPanelPreferences.YouTubeColor.g; set => RiftPulseChatPanelPreferences.SetYouTubeG(value); }
        [UIValue("youtube-blue")]
        public float YouTubeBlue { get => RiftPulseChatPanelPreferences.YouTubeColor.b; set => RiftPulseChatPanelPreferences.SetYouTubeB(value); }

        [UIAction("chat-text-small")]
        public void SetChatTextSmall() => RiftPulseChatPanelPreferences.SetTextSize(2.3f);
        [UIAction("chat-text-normal")]
        public void SetChatTextNormal() => RiftPulseChatPanelPreferences.SetTextSize(3.5f);
        [UIAction("chat-text-big")]
        public void SetChatTextBig() => RiftPulseChatPanelPreferences.SetTextSize(4.8f);

        [UIAction("toggle-name-color-mode")]
        public void ToggleNameColorMode()
        {
            RiftPulseChatPanelPreferences.ToggleNameColorMode();
            RefreshNameColorModeLabel();
        }

        [UIAction("open-twitch-color-picker")]
        public void OpenTwitchColorPicker() => RiftPulseChatColorPicker.Show("twitch");

        [UIAction("open-tiktok-color-picker")]
        public void OpenTikTokColorPicker() => RiftPulseChatColorPicker.Show("tiktok");

        [UIAction("open-youtube-color-picker")]
        public void OpenYouTubeColorPicker() => RiftPulseChatColorPicker.Show("youtube");
    }

    public sealed class RiftPulseChatSettingsFlowCoordinator : FlowCoordinator
    {
        private readonly RiftPulseChatSettingsViewController _settingsView =
            BeatSaberUI.CreateViewController<RiftPulseChatSettingsViewController>();

        public static void Present()
        {
            RiftPulseFlowCoordinator.ShowChatPanelSettings();
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                SetTitle("Chat Panel Settings");
                showBackButton = true;
            }
            if (addedToHierarchy)
            {
                RiftPulseChatPanelPreferences.BeginSettingsEdit();
                ProvideInitialViewControllers(_settingsView);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseChatPanelPreferences.EndSettingsEdit();
            RiftPulseFlowCoordinator.CloseChatPanelSettings(this);
        }
    }

    [ViewDefinition("RiftPulse.Pcvr.chatmodulesettings.bsml")]
    public sealed class RiftPulseChatModuleSettingsViewController : BSMLAutomaticViewController
    {
        [UIValue("chat-module-rotation-x")]
        public float RotationX
        {
            get => RiftPulseChatPanelPreferences.RotationX;
            set => RiftPulseChatPanelPreferences.SetRotationX(value);
        }

        [UIValue("chat-module-rotation-y")]
        public float RotationY
        {
            get => RiftPulseChatPanelPreferences.RotationY;
            set => RiftPulseChatPanelPreferences.SetRotationY(value);
        }

        [UIValue("chat-module-rotation-z")]
        public float RotationZ
        {
            get => RiftPulseChatPanelPreferences.RotationZ;
            set => RiftPulseChatPanelPreferences.SetRotationZ(value);
        }
    }

    public sealed class RiftPulseChatModuleSettingsFlowCoordinator : FlowCoordinator
    {
        private readonly RiftPulseChatModuleSettingsViewController _settingsView =
            BeatSaberUI.CreateViewController<RiftPulseChatModuleSettingsViewController>();

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                SetTitle("Chat Module Settings");
                showBackButton = true;
            }
            if (addedToHierarchy) ProvideInitialViewControllers(_settingsView);
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseFlowCoordinator.CloseChatModuleSettings(this);
        }
    }

    [ViewDefinition("RiftPulse.Pcvr.bsrsettings.bsml")]
    public sealed class RiftPulseBsrSettingsViewController : BSMLAutomaticViewController
    {
        [UIComponent("bsrSettingsRoot")]
        private Transform _settingsRoot = null!;

        [UIComponent("bsrProfileLabel")]
        private TextMeshProUGUI _bsrProfileLabel = null!;

        [UIAction("#post-parse")]
        public void OnPostParse() { RiftPulseSettingsLayout.Apply(_settingsRoot); RefreshProfileLabel(); }

        private void RefreshProfileLabel()
        {
            if (_bsrProfileLabel != null)
                _bsrProfileLabel.text = RiftPulseSongRequestPanel.EditingGameplayProfile
                    ? "EDITING: IN-GAME PROFILE" : "EDITING: LOBBY PROFILE";
        }

        private void SelectProfile(bool gameplay)
        {
            RiftPulseSongRequestPanel.SelectPlacementProfile(gameplay);
            RefreshProfileLabel();
            NotifyPropertyChanged(nameof(PanelX));
            NotifyPropertyChanged(nameof(PanelY));
            NotifyPropertyChanged(nameof(PanelZ));
            NotifyPropertyChanged(nameof(PanelRotationX));
            NotifyPropertyChanged(nameof(PanelRotationY));
            NotifyPropertyChanged(nameof(PanelRotationZ));
            NotifyPropertyChanged(nameof(PanelWidth));
            NotifyPropertyChanged(nameof(PanelHeight));
            NotifyPropertyChanged(nameof(PanelRotationX));
            NotifyPropertyChanged(nameof(PanelRotationY));
            NotifyPropertyChanged(nameof(PanelRotationZ));
        }

        [UIAction("bsr-edit-lobby-profile")]
        public void EditLobbyProfile() => SelectProfile(false);

        [UIAction("bsr-edit-game-profile")]
        public void EditGameProfile() => SelectProfile(true);

        [UIValue("bsr-command")]
        public string RequestCommand
        {
            get => RiftPulsePairingViewController.BsrCommand;
            set => RiftPulsePairingViewController.BsrCommand = value ?? "";
        }

        [UIValue("bsr-cooldown")]
        public float RequesterCooldown
        {
            get => RiftPulsePairingViewController.BsrRequesterCooldownSeconds;
            set => RiftPulsePairingViewController.BsrRequesterCooldownSeconds = value;
        }

        [UIValue("bsr-queue-limit")]
        public float QueueLimit
        {
            get => RiftPulsePairingViewController.BsrQueueLimit;
            set => RiftPulsePairingViewController.BsrQueueLimit = value;
        }

        [UIValue("bsr-panel-x")]
        public float PanelX { get => RiftPulseSongRequestPanel.PanelX; set => RiftPulseSongRequestPanel.PanelX = value; }

        [UIValue("bsr-panel-y")]
        public float PanelY { get => RiftPulseSongRequestPanel.PanelY; set => RiftPulseSongRequestPanel.PanelY = value; }

        [UIValue("bsr-panel-z")]
        public float PanelZ { get => RiftPulseSongRequestPanel.PanelZ; set => RiftPulseSongRequestPanel.PanelZ = value; }

        [UIValue("bsr-panel-width")]
        public float PanelWidth { get => RiftPulseSongRequestPanel.PanelWidth; set => RiftPulseSongRequestPanel.PanelWidth = value; }

        [UIValue("bsr-panel-height")]
        public float PanelHeight { get => RiftPulseSongRequestPanel.PanelHeight; set => RiftPulseSongRequestPanel.PanelHeight = value; }

        [UIValue("bsr-panel-rotation-x")]
        public float PanelRotationX { get => RiftPulseSongRequestPanel.PanelRotationX; set => RiftPulseSongRequestPanel.PanelRotationX = value; }

        [UIValue("bsr-panel-rotation-y")]
        public float PanelRotationY { get => RiftPulseSongRequestPanel.PanelRotationY; set => RiftPulseSongRequestPanel.PanelRotationY = value; }

        [UIValue("bsr-panel-rotation-z")]
        public float PanelRotationZ { get => RiftPulseSongRequestPanel.PanelRotationZ; set => RiftPulseSongRequestPanel.PanelRotationZ = value; }

        [UIAction("save-bsr-settings")]
        public async void SaveClicked()
        {
            var active = RiftPulseFlowCoordinator.ActivePairingView;
            if (active != null) await active.SaveBsrConfiguration();
        }

        [UIAction("recenter-bsr-panel")]
        public void RecenterPanel()
        {
            RiftPulseSongRequestPanel.Recenter();
        }

    }

    public sealed class RiftPulseBsrSettingsFlowCoordinator : FlowCoordinator
    {
        private readonly RiftPulseBsrSettingsViewController _settingsView =
            BeatSaberUI.CreateViewController<RiftPulseBsrSettingsViewController>();

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation) { SetTitle("Song Request Settings"); showBackButton = true; }
            if (addedToHierarchy)
            {
                RiftPulseSongRequestPanel.BeginPlacementProfileEdit();
                ProvideInitialViewControllers(_settingsView);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseSongRequestPanel.EndPlacementProfileEdit();
            RiftPulseFlowCoordinator.CloseBsrSettings(this);
        }
    }
    [ViewDefinition("RiftPulse.Pcvr.moduleSettings.bsml")]
    public sealed class RiftPulseModuleSettingsViewController : BSMLAutomaticViewController
    {
        [UIAction("toggle-chat-module")]
        public void ToggleChatModule() => RiftPulseFlowCoordinator.ActivePairingView?.ToggleChatPreview();

        [UIAction("toggle-bsr-module")]
        public void ToggleBsrModule() => RiftPulseFlowCoordinator.ActivePairingView?.ToggleBsrPreview();

        [UIAction("toggle-audio-module")]
        public void ToggleAudioModule() => RiftPulseFlowCoordinator.ActivePairingView?.ToggleAudioModulePreview();
    }

    public sealed class RiftPulseModuleSettingsFlowCoordinator : FlowCoordinator
    {
        private readonly RiftPulseModuleSettingsViewController _settingsView =
            BeatSaberUI.CreateViewController<RiftPulseModuleSettingsViewController>();

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation) { SetTitle("RiftPulse Module Settings"); showBackButton = true; }
            if (addedToHierarchy) ProvideInitialViewControllers(_settingsView);
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseFlowCoordinator.CloseModuleSettings(this);
        }
    }

    [ViewDefinition("RiftPulse.Pcvr.audioSettings.bsml")]
    public sealed class RiftPulseAudioSettingsViewController : BSMLAutomaticViewController
    {
        [UIComponent("audioSettingsRoot")]
        private Transform _settingsRoot = null!;

        [UIComponent("ttsToggleButton")]
        private Button _ttsToggleButton = null!;

        [UIComponent("soundToggleButton")]
        private Button _soundToggleButton = null!;

        private TextMeshProUGUI? _ttsToggleText;
        private TextMeshProUGUI? _soundToggleText;

        [UIAction("#post-parse")]
        public void OnPostParse()
        {
            RiftPulseSettingsLayout.Apply(_settingsRoot);
            _ttsToggleText = _ttsToggleButton != null ? _ttsToggleButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            _soundToggleText = _soundToggleButton != null ? _soundToggleButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            if (_ttsToggleText != null) _ttsToggleText.text = RiftPulseAudioRuntime.TtsEnabled ? "DISABLE TTS" : "ENABLE TTS";
            if (_soundToggleText != null) _soundToggleText.text = RiftPulseAudioRuntime.SoundAlertsEnabled ? "DISABLE ALERTS" : "ENABLE ALERTS";
        }

        [UIValue("tts-rate")]
        public float TtsRate { get => RiftPulseAudioRuntime.TtsRate; set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("tts", "rate", value); }
        [UIValue("tts-pitch")]
        public float TtsPitch { get => RiftPulseAudioRuntime.TtsPitch; set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("tts", "pitch", value); }
        [UIValue("tts-volume")]
        public float TtsVolume { get => RiftPulseAudioRuntime.TtsVolume; set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("tts", "volume", value); }
        [UIValue("sound-master-volume")]
        public float SoundMasterVolume { get => RiftPulseAudioRuntime.SoundMasterVolume; set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value); }
        [UIValue("sound-follow-volume")]
        public float SoundFollowVolume { get => RiftPulseAudioRuntime.SoundEventVolume("follow"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "follow"); }
        [UIValue("sound-subscription-volume")]
        public float SoundSubscriptionVolume { get => RiftPulseAudioRuntime.SoundEventVolume("subscription"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "subscription"); }
        [UIValue("sound-gift-volume")]
        public float SoundGiftVolume { get => RiftPulseAudioRuntime.SoundEventVolume("gift"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "gift"); }
        [UIValue("sound-bits-volume")]
        public float SoundBitsVolume { get => RiftPulseAudioRuntime.SoundEventVolume("bits"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "bits"); }
        [UIValue("sound-super_chat-volume")]
        public float SoundSuperChatVolume { get => RiftPulseAudioRuntime.SoundEventVolume("super_chat"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "super_chat"); }
        [UIValue("sound-super_sticker-volume")]
        public float SoundSuperStickerVolume { get => RiftPulseAudioRuntime.SoundEventVolume("super_sticker"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "super_sticker"); }
        [UIValue("sound-raid-volume")]
        public float SoundRaidVolume { get => RiftPulseAudioRuntime.SoundEventVolume("raid"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "raid"); }
        [UIValue("sound-like-volume")]
        public float SoundLikeVolume { get => RiftPulseAudioRuntime.SoundEventVolume("like"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "like"); }
        [UIValue("sound-share-volume")]
        public float SoundShareVolume { get => RiftPulseAudioRuntime.SoundEventVolume("share"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "share"); }
        [UIValue("sound-member_join-volume")]
        public float SoundMemberJoinVolume { get => RiftPulseAudioRuntime.SoundEventVolume("member_join"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "member_join"); }
        [UIValue("sound-donation-volume")]
        public float SoundDonationVolume { get => RiftPulseAudioRuntime.SoundEventVolume("donation"); set => _ = RiftPulseAudioRuntime.SetNumericSettingAsync("soundAlerts", "volume", value, "donation"); }
        [UIAction("toggle-tts")]
        public async void ToggleTts()
        {
            try
            {
                await RiftPulseAudioRuntime.SetFeatureEnabledAsync("tts", !RiftPulseAudioRuntime.TtsEnabled);
                RefreshLabels();
            }
            catch (Exception) { }
        }

        [UIAction("toggle-sound-alerts")]
        public async void ToggleSoundAlerts()
        {
            try
            {
                await RiftPulseAudioRuntime.SetFeatureEnabledAsync("soundAlerts", !RiftPulseAudioRuntime.SoundAlertsEnabled);
                RefreshLabels();
            }
            catch (Exception) { }
        }

        [UIAction("test-subscription")]
        public void TestSubscription() => RiftPulseAudioRuntime.TestSoundPreview("subscription");
        [UIAction("test-gift")]
        public void TestGift() => RiftPulseAudioRuntime.TestSoundPreview("gift");
        [UIAction("test-bits")]
        public void TestBits() => RiftPulseAudioRuntime.TestSoundPreview("bits");
        [UIAction("test-super-chat")]
        public void TestSuperChat() => RiftPulseAudioRuntime.TestSoundPreview("super_chat");
        [UIAction("test-super-sticker")]
        public void TestSuperSticker() => RiftPulseAudioRuntime.TestSoundPreview("super_sticker");
        [UIAction("test-raid")]
        public void TestRaid() => RiftPulseAudioRuntime.TestSoundPreview("raid");
        [UIAction("test-like")]
        public void TestLike() => RiftPulseAudioRuntime.TestSoundPreview("like");
        [UIAction("test-share")]
        public void TestShare() => RiftPulseAudioRuntime.TestSoundPreview("share");
        [UIAction("test-member-join")]
        public void TestMemberJoin() => RiftPulseAudioRuntime.TestSoundPreview("member_join");
        [UIAction("test-donation")]
        public void TestDonation() => RiftPulseAudioRuntime.TestSoundPreview("donation");

        [UIAction("test-tts")]
        public void TestTts() => RiftPulseAudioRuntime.TestTtsPreview();

        [UIAction("test-follow")]
        public void TestFollow() => RiftPulseAudioRuntime.TestSoundPreview("follow");

        [UIAction("download-sounds")]
        public async void DownloadSounds()
        {
            try { await RiftPulseAudioRuntime.DownloadAllSoundsAsync(); }
            catch (Exception) { }
        }
    }

    public sealed class RiftPulseAudioSettingsFlowCoordinator : FlowCoordinator
    {
        private readonly RiftPulseAudioSettingsViewController _settingsView =
            BeatSaberUI.CreateViewController<RiftPulseAudioSettingsViewController>();

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation) { SetTitle("TTS / Sound Alerts"); showBackButton = true; }
            if (addedToHierarchy) ProvideInitialViewControllers(_settingsView);
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseFlowCoordinator.CloseAudioSettings(this);
        }
    }

    public sealed class RiftPulseFlowCoordinator : FlowCoordinator
    {
        private static RiftPulseFlowCoordinator? _activeInstance;

        internal static RiftPulsePairingViewController? ActivePairingView => _activeInstance?._pairingView;

        internal static void UpdateAccountPlanStatus(string status)
        {
            _activeInstance?._pairingView.SetAccountPlanStatus(status);
        }
        private readonly RiftPulsePairingViewController _pairingView =
            BeatSaberUI.CreateViewController<RiftPulsePairingViewController>();
        private readonly RiftPulseChatSettingsFlowCoordinator _chatSettingsCoordinator =
            BeatSaberUI.CreateFlowCoordinator<RiftPulseChatSettingsFlowCoordinator>();
        private readonly RiftPulseBsrSettingsFlowCoordinator _bsrSettingsCoordinator =
            BeatSaberUI.CreateFlowCoordinator<RiftPulseBsrSettingsFlowCoordinator>();
        private readonly RiftPulseChatModuleSettingsFlowCoordinator _chatModuleSettingsCoordinator =
            BeatSaberUI.CreateFlowCoordinator<RiftPulseChatModuleSettingsFlowCoordinator>();
        private readonly RiftPulseModuleSettingsFlowCoordinator _moduleSettingsCoordinator =
            BeatSaberUI.CreateFlowCoordinator<RiftPulseModuleSettingsFlowCoordinator>();
        private readonly RiftPulseAudioSettingsFlowCoordinator _audioSettingsCoordinator =
            BeatSaberUI.CreateFlowCoordinator<RiftPulseAudioSettingsFlowCoordinator>();

        internal static void ShowModuleSettings()
        {
            if (_activeInstance == null) return;
            _activeInstance.PresentFlowCoordinator(_activeInstance._moduleSettingsCoordinator);
        }

        internal static void CloseModuleSettings(RiftPulseModuleSettingsFlowCoordinator settings)
        {
            if (_activeInstance == null) return;
            _activeInstance.DismissFlowCoordinator(settings);
        }

        internal static void ShowAudioSettings()
        {
            if (_activeInstance == null) return;
            _activeInstance.PresentFlowCoordinator(_activeInstance._audioSettingsCoordinator);
        }

        internal static void CloseAudioSettings(RiftPulseAudioSettingsFlowCoordinator settings)
        {
            if (_activeInstance == null) return;
            _activeInstance.DismissFlowCoordinator(settings);
        }

        internal static void ShowChatPanelSettings()
        {
            if (_activeInstance == null) return;
            _activeInstance.PresentFlowCoordinator(_activeInstance._chatSettingsCoordinator);
        }

        internal static void CloseChatPanelSettings(RiftPulseChatSettingsFlowCoordinator settings)
        {
            if (_activeInstance == null) return;
            _activeInstance.DismissFlowCoordinator(settings);
        }

        internal static void ShowChatModuleSettings()
        {
            if (_activeInstance == null) return;
            _activeInstance.PresentFlowCoordinator(_activeInstance._chatModuleSettingsCoordinator);
        }

        internal static void CloseChatModuleSettings(RiftPulseChatModuleSettingsFlowCoordinator settings)
        {
            if (_activeInstance == null) return;
            _activeInstance.DismissFlowCoordinator(settings);
        }

        internal static void ShowBsrSettings()
        {
            if (_activeInstance == null) return;
            _activeInstance.PresentFlowCoordinator(_activeInstance._bsrSettingsCoordinator);
        }

        internal static void CloseBsrSettings(RiftPulseBsrSettingsFlowCoordinator settings)
        {
            if (_activeInstance == null) return;
            _activeInstance.DismissFlowCoordinator(settings);
        }

        public static void Present()
        {
            var coordinator = BeatSaberUI.CreateFlowCoordinator<RiftPulseFlowCoordinator>();
            BeatSaberUI.MainFlowCoordinator.PresentFlowCoordinator(coordinator);
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (addedToHierarchy) _activeInstance = this;
            if (firstActivation)
            {
                showBackButton = true;
            }

            if (addedToHierarchy)
            {
                ProvideInitialViewControllers(_pairingView);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            BeatSaberUI.MainFlowCoordinator.DismissFlowCoordinator(this);
        }
    }
}
