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
        private const string ModVersion = "0.3.48";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        private bool _connecting;

        public string PairingCode { get; private set; } = "-----";
        public string StatusText { get; private set; } = "Connect your Beat Saber installation to your RiftPulse account.";
        public string AccountPlanStatus { get; private set; } = "ACCOUNT PLAN: CHECKING";
        public string ChatToggleLabel { get; private set; } = "CHAT MODULE: OFF (UI PREVIEW)";
        public string BsrToggleLabel { get; private set; } = "BSR MODULE: OFF (UI PREVIEW)";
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

        [UIComponent("customizeChatPanelButton")]
        private Button _customizeChatPanelButton = null!;

        [UIComponent("chatToggleButton")]
        private Button _chatToggleButton = null!;

        [UIComponent("bsrToggleButton")]
        private Button _bsrToggleButton = null!;

        private TextMeshProUGUI? _connectButtonText;
        private TextMeshProUGUI? _customizeChatPanelButtonText;
        private TextMeshProUGUI? _chatToggleButtonText;
        private TextMeshProUGUI? _bsrToggleButtonText;

        [UIAction("#post-parse")]
        public void OnPostParse()
        {
            _connectButtonText = _connectButton != null
                ? _connectButton.GetComponentInChildren<TextMeshProUGUI>()
                : null;
            _customizeChatPanelButtonText = _customizeChatPanelButton != null
                ? _customizeChatPanelButton.GetComponentInChildren<TextMeshProUGUI>(true)
                : null;
            if (_customizeChatPanelButton != null)
            {
                _customizeChatPanelButton.gameObject.SetActive(true);
                _customizeChatPanelButton.interactable = true;
                var buttonImage = _customizeChatPanelButton.GetComponentInChildren<Image>(true);
                if (buttonImage != null) buttonImage.color = new Color(0.42f, 0.24f, 0.78f, 1f);
            }
            if (_customizeChatPanelButtonText != null)
            {
                _customizeChatPanelButtonText.gameObject.SetActive(true);
                _customizeChatPanelButtonText.enabled = true;
                _customizeChatPanelButtonText.color = Color.white;
                _customizeChatPanelButtonText.alpha = 1f;
            }
            _chatToggleButtonText = _chatToggleButton != null
                ? _chatToggleButton.GetComponentInChildren<TextMeshProUGUI>()
                : null;
            _bsrToggleButtonText = _bsrToggleButton != null
                ? _bsrToggleButton.GetComponentInChildren<TextMeshProUGUI>()
                : null;

            if (_connectButton == null || _pairingCodeText == null || _statusText == null ||
                _accountPlanStatusText == null || _connectButtonText == null || _customizeChatPanelButtonText == null ||
                _chatToggleButtonText == null || _bsrToggleButtonText == null)
            {
                StatusText = "A RiftPulse menu control could not initialize. Reinstall the PCVR package and check the BSML dependency.";
            }

            RefreshUi();
            _ = ResumeDevicePairing();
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
                _connectButtonText.text = _connecting ? "GENERATING CODE..." :
                    (_hasPairedThisSession ? "GENERATE NEW CODE" : "GENERATE SECURE CODE");
            if (_customizeChatPanelButtonText != null) _customizeChatPanelButtonText.text = "OPEN DISPLAY LAB";
            var visibleStatus = string.IsNullOrWhiteSpace(ModulePreviewStatus)
                ? StatusText : ModulePreviewStatus;
            if (_statusText != null) _statusText.text = CompactStatus(visibleStatus, 38);
            if (_accountPlanStatusText != null) _accountPlanStatusText.text = AccountPlanStatus;
            if (_chatToggleButtonText != null) _chatToggleButtonText.text = ChatToggleLabel;
            if (_bsrToggleButtonText != null) _bsrToggleButtonText.text = BsrToggleLabel;
        }

        internal void SetAccountPlanStatus(string status)
        {
            AccountPlanStatus = CompactStatus(status, 40);
            if (_accountPlanStatusText != null) _accountPlanStatusText.text = AccountPlanStatus;
        }

        private bool _hasPairedThisSession;
        private bool _chatPreviewEnabled;
        private bool _bsrPreviewEnabled;

        public RiftPulsePairingViewController()
        {
            LoadModulePreviewSettings();
            ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON (LOCAL SAVED PREVIEW)" : "CHAT MODULE: OFF (LOCAL SAVED PREVIEW)";
            BsrToggleLabel = _bsrPreviewEnabled ? "BSR MODULE: ON (LOCAL SAVED PREVIEW)" : "BSR MODULE: OFF (LOCAL SAVED PREVIEW)";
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
            try
            {
                if (!File.Exists(SettingsPath)) return;
                var values = File.ReadAllLines(SettingsPath);
                _chatPreviewEnabled = values.Length > 0 && values[0] == "1";
                _bsrPreviewEnabled = values.Length > 1 && values[1] == "1";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void SaveModulePreviewSettings()
        {
            try
            {
                File.WriteAllLines(SettingsPath, new[] { _chatPreviewEnabled ? "1" : "0", _bsrPreviewEnabled ? "1" : "0" });
            }
            catch (IOException)
            {
                ModulePreviewStatus = "Could not save module settings in UserData/RiftPulse. Check folder permissions.";
                RefreshUi();
            }
            catch (UnauthorizedAccessException)
            {
                ModulePreviewStatus = "Could not save module settings in UserData/RiftPulse. Check folder permissions.";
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
        internal static string BsrCommand = "!bsr";
        internal static float BsrRequesterCooldownSeconds = 30f;
        internal static float BsrQueueLimit = 25f;

        internal async Task SaveBsrConfiguration()
        {
            if (!_hasPairedThisSession) { ModulePreviewStatus = "Pair this installation before changing BSR settings."; RefreshUi(); return; }
            var command = Regex.Replace(BsrCommand ?? "!bsr", "[^!a-zA-Z0-9_-]", "").ToLowerInvariant();
            if (!Regex.IsMatch(command, "^![a-z0-9_-]{1,19}$")) command = "!bsr";
            BsrCommand = command;
            var cooldown = Math.Max(0, Math.Min(3600, (int)Math.Round(BsrRequesterCooldownSeconds)));
            var limit = Math.Max(1, Math.Min(50, (int)Math.Round(BsrQueueLimit)));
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
                ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON (ACCOUNT SYNCED)" : "CHAT MODULE: OFF (ACCOUNT SYNCED)";
                BsrToggleLabel = _bsrPreviewEnabled ? "BSR MODULE: ON (ACCOUNT SYNCED)" : "BSR MODULE: OFF (ACCOUNT SYNCED)";
                ModulePreviewStatus = "Module settings saved to your RiftPulse account.";
                RefreshUi();
            }
            catch (Exception)
            {
                ModulePreviewStatus = "Could not sync module settings. Check connection and confirm this installation is paired.";
                RefreshUi();
            }
        }

        private async Task LoadAccountModuleSettings()
        {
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
                            _hasPairedThisSession = false;
                            ModulePreviewStatus = (int)response.StatusCode == 401
                                ? "This PCVR device's pairing record is missing or expired. Choose GENERATE PAIRING CODE and link this installation again to restore its chat feed."
                                : "Pair this installation before syncing module settings.";
                            RefreshUi();
                            return;
                        }
                        _hasPairedThisSession = true;
                        PairingCode = "LINKED";
                        var payload = await response.Content.ReadAsStringAsync();
                        var chatMatch = Regex.Match(payload, "\\\"chat\\\"\\s*:\\s*\\{[^}]*\\\"enabled\\\"\\s*:\\s*(true|false)", RegexOptions.Singleline);
                        var bsrMatch = Regex.Match(payload, "\\\"bsr-song-request\\\"\\s*:\\s*\\{[^}]*\\\"enabled\\\"\\s*:\\s*(true|false)", RegexOptions.Singleline);
                        if (chatMatch.Success) _chatPreviewEnabled = chatMatch.Groups[1].Value == "true";
                        if (bsrMatch.Success) _bsrPreviewEnabled = bsrMatch.Groups[1].Value == "true";
                        var commandMatch = Regex.Match(payload, "\"bsr-song-request\"\\s*:\\s*\\{.*?\"settings\"\\s*:\\s*\\{.*?\"command\"\\s*:\\s*\"([^\\\"]+)\"", RegexOptions.Singleline);
                        var cooldownMatch = Regex.Match(payload, "\"requesterCooldownSeconds\"\\s*:\\s*(\\d+)");
                        var limitMatch = Regex.Match(payload, "\"queueLimit\"\\s*:\\s*(\\d+)");
                        if (commandMatch.Success) BsrCommand = commandMatch.Groups[1].Value;
                        if (cooldownMatch.Success) BsrRequesterCooldownSeconds = Math.Max(0, Math.Min(3600, int.Parse(cooldownMatch.Groups[1].Value)));
                        if (limitMatch.Success) BsrQueueLimit = Math.Max(1, Math.Min(50, int.Parse(limitMatch.Groups[1].Value)));
                        SaveModulePreviewSettings();
                        ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON (ACCOUNT SYNCED)" : "CHAT MODULE: OFF (ACCOUNT SYNCED)";
                        BsrToggleLabel = _bsrPreviewEnabled ? "BSR MODULE: ON (ACCOUNT SYNCED)" : "BSR MODULE: OFF (ACCOUNT SYNCED)";
                        ModulePreviewStatus = "Module settings synced. Song requests are ready when BSR is enabled.";
                        RefreshUi();

                    }
                }
            }
            catch (Exception) { /* Keep local preview values if account sync cannot be reached. */ }
        }

        [UIAction("connect-click")]
        public async void ConnectClicked()
        {
            if (_connecting) return;
            _connecting = true;
            ModulePreviewStatus = string.Empty;
            PairingCode = "�����";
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


    [ViewDefinition("RiftPulse.Pcvr.chatsettings.bsml")]
    public sealed class RiftPulseChatSettingsViewController : BSMLAutomaticViewController
    {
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

        [UIAction("toggle-name-color-mode")]
        public void ToggleNameColorMode()
        {
            RiftPulseChatPanelPreferences.ToggleNameColorMode();
        }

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
            if (addedToHierarchy) ProvideInitialViewControllers(_settingsView);
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseFlowCoordinator.CloseBsrSettings(this);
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
                SetTitle("RiftPulse");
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
