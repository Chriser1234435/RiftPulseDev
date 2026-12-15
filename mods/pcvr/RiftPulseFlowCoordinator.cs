using System;
using System.IO;
using System.Linq;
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
        private const string ModVersion = "0.7.1";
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

        [UIComponent("riftPulseRoot")]
        private Transform _riftPulseRoot = null!;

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
            if (_settingsButton != null) TintButton(_settingsButton, new Color(0.12f, 0.24f, 0.38f, 1f));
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
            if (_settingsButtonText != null) StyleOutlinedButtonText(_settingsButtonText);

            if (_connectButton == null || _premiumRefreshButton == null || _pairingCodeText == null || _statusText == null ||
                _accountPlanStatusText == null || _connectButtonText == null || _mainTitleText == null ||
                _chatToggleButtonText == null || _bsrToggleButtonText == null || _audioOpenButtonText == null || _settingsButtonText == null)
            {
                StatusText = "A RiftPulse menu control could not initialize. Reinstall the PCVR package and check the BSML dependency.";
            }

            RiftPulseModuleRegistry.ModulesChanged -= ApplyInstalledModuleCards;
            RiftPulseModuleRegistry.ModulesChanged += ApplyInstalledModuleCards;
            ApplyInstalledModuleCards();
            SetColumnLayout(_deviceLinkColumn, 27f, 24f, 0.9f);
            SetColumnLayout(_moduleHub, 86f, 80f, 2.0f);
            if (_moduleCards != null)
            {
                var cardsLayout = _moduleCards.GetComponent<LayoutElement>();
                if (cardsLayout == null) cardsLayout = _moduleCards.gameObject.AddComponent<LayoutElement>();
                cardsLayout.minWidth = 76f;
                cardsLayout.preferredWidth = 80f;
                cardsLayout.flexibleWidth = 1f;
                cardsLayout.flexibleHeight = 0f;
            }
            SetColumnLayout(_chatModuleCard, 26f, 23f, 1f);
            SetColumnLayout(_bsrModuleCard, 26f, 23f, 1f);
            SetColumnLayout(_audioModuleCard, 26f, 23f, 1f);
            var outerRow = _deviceLinkColumn != null && _deviceLinkColumn.parent != null
                ? _deviceLinkColumn.parent.GetComponent<HorizontalLayoutGroup>() : null;
            if (outerRow != null)
            {
                outerRow.spacing = 3f;
                outerRow.childControlWidth = true;
                outerRow.childForceExpandWidth = true;
                outerRow.childControlHeight = true;
                outerRow.childForceExpandHeight = false;
            }
            StyleReadableText(_deviceLinkColumn, 1.2f, 3.0f);
            StyleReadableText(_moduleHub, 1.2f, 3.4f);
            StyleModuleCards(_moduleCards);
            if (_pairingCodeText != null)
            {
                _pairingCodeText.enableAutoSizing = true;
                _pairingCodeText.fontSizeMin = 3.2f;
                _pairingCodeText.fontSizeMax = 5.3f;
                _pairingCodeText.enableWordWrapping = false;
                _pairingCodeText.overflowMode = TextOverflowModes.Ellipsis;
            }
            if (_statusText != null)
            {
                _statusText.enableAutoSizing = true;
                _statusText.fontSizeMin = 1.0f;
                _statusText.fontSizeMax = 1.7f;
                _statusText.enableWordWrapping = true;
            }
            if (_accountPlanStatusText != null)
            {
                _accountPlanStatusText.enableAutoSizing = true;
                _accountPlanStatusText.fontSizeMin = 1.2f;
                _accountPlanStatusText.fontSizeMax = 2.0f;
                _accountPlanStatusText.enableWordWrapping = true;
            }
            // The BSML <bg> wrapper and both round-rect panels can inherit HMUI ImageViewBase gradient colors.
            // Force all three surfaces to the same solid dark UI material.
            if (_riftPulseRoot != null && _riftPulseRoot.parent != null)
                TintDarkPanel(_riftPulseRoot.parent);
            TintDarkPanel(_deviceLinkColumn!);
            TintDarkPanel(_moduleHub!);
            RiftPulseTextureFactory.ApplyUiMaterialToSubtree(_riftPulseRoot);
            ApplyMainMenuBackdrop();

            if (_mainTitleText != null)
            {
                var titleLayout = _mainTitleText.GetComponent<LayoutElement>();
                if (titleLayout == null) titleLayout = _mainTitleText.gameObject.AddComponent<LayoutElement>();
                titleLayout.minWidth = 45f;
                titleLayout.preferredWidth = 58f;
                titleLayout.flexibleWidth = 1f;
                _mainTitleText.enableAutoSizing = true;
                _mainTitleText.fontSizeMin = 3.2f;
                _mainTitleText.fontSizeMax = 5.0f;
                _mainTitleText.enableWordWrapping = false;
                _mainTitleText.overflowMode = TextOverflowModes.Ellipsis;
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

        private static void StyleReadableText(Transform? panel, float minimumSize, float maximumSize)
        {
            if (panel == null) return;
            foreach (var label in panel.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                label.color = new Color(0.96f, 0.98f, 1f, 1f);
                label.enableAutoSizing = true;
                label.fontSizeMin = minimumSize;
                label.fontSizeMax = maximumSize;
                label.enableWordWrapping = true;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.alignment = TextAlignmentOptions.Center;
                var rect = label.rectTransform;
                if (rect != null)
                {
                    var layout = label.GetComponent<LayoutElement>();
                    if (layout == null) layout = label.gameObject.AddComponent<LayoutElement>();
                    layout.minWidth = 0f;
                    layout.flexibleWidth = 1f;
                    layout.minHeight = Mathf.Max(layout.minHeight, 4f);
                    layout.flexibleHeight = 0f;
                }
            }
        }

        private static void StyleModuleCards(Transform? cards)
        {
            if (cards == null) return;
            var row = cards.GetComponent<HorizontalLayoutGroup>();
            if (row != null)
            {
                row.spacing = 2.5f;
                row.childControlWidth = true;
                row.childForceExpandWidth = true;
                row.childControlHeight = true;
                row.childForceExpandHeight = false;
            }

            foreach (Transform card in cards)
            {
                var cardLayout = card.GetComponent<LayoutElement>();
                if (cardLayout == null) cardLayout = card.gameObject.AddComponent<LayoutElement>();
                cardLayout.minWidth = 24f;
                cardLayout.preferredWidth = 27f;
                cardLayout.flexibleWidth = 1f;
                cardLayout.flexibleHeight = 0f;

                var column = card.GetComponent<VerticalLayoutGroup>();
                if (column != null)
                {
                    column.spacing = 2f;
                    column.childControlWidth = true;
                    column.childForceExpandWidth = true;
                    column.childControlHeight = true;
                    column.childForceExpandHeight = false;
                }

                var labels = card.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (var i = 0; i < labels.Length; i++)
                {
                    var label = labels[i];
                    label.enableAutoSizing = true;
                    label.fontSizeMin = i == 0 ? 1.65f : 1.2f;
                    label.fontSizeMax = i == 0 ? 2.7f : 1.85f;
                    label.enableWordWrapping = true;
                    label.overflowMode = TextOverflowModes.Ellipsis;
                    label.alignment = TextAlignmentOptions.Center;
                    var labelLayout = label.GetComponent<LayoutElement>();
                    if (labelLayout == null) labelLayout = label.gameObject.AddComponent<LayoutElement>();
                    labelLayout.minWidth = 0f;
                    labelLayout.flexibleWidth = 1f;
                    labelLayout.minHeight = i == 0 ? 5f : 6f;
                    labelLayout.preferredHeight = i == 0 ? 6f : 7.5f;
                    labelLayout.flexibleHeight = 0f;
                }

                foreach (var button in card.GetComponentsInChildren<Button>(true))
                {
                    var buttonLayout = button.GetComponent<LayoutElement>();
                    if (buttonLayout == null) buttonLayout = button.gameObject.AddComponent<LayoutElement>();
                    buttonLayout.minWidth = 0f;
                    buttonLayout.flexibleWidth = 1f;
                    buttonLayout.minHeight = 6f;
                    buttonLayout.preferredHeight = 6.5f;
                    buttonLayout.flexibleHeight = 0f;
                    var buttonLabel = button.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (buttonLabel != null)
                    {
                        buttonLabel.enableAutoSizing = true;
                        buttonLabel.fontSizeMin = 1.35f;
                        buttonLabel.fontSizeMax = 2.2f;
                        buttonLabel.enableWordWrapping = false;
                        buttonLabel.overflowMode = TextOverflowModes.Ellipsis;
                        buttonLabel.alignment = TextAlignmentOptions.Center;
                    }
                }
            }
            var cardsRect = cards as RectTransform;
            if (cardsRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(cardsRect);
        }

        private static Material? GetMenuUiMaterial()
        {
            return RiftPulseTextureFactory.GetUiMaterial();
        }

        private static void ApplyUiGraphicColor(Graphic graphic, Color color)
        {
            if (graphic == null) return;
            graphic.enabled = true;
            if (graphic is Image image)
            {
                RiftPulseTextureFactory.ApplySolidColor(image, color, image.raycastTarget);
                return;
            }

            // Preserve authored text colors; only image/surface graphics receive textures.
            graphic.color = color;
            graphic.SetAllDirty();
        }

        private static Sprite GetSolidPanelSprite()
        {
            return RiftPulseTextureFactory.GetSolidColorSprite(new Color(0.008f, 0.018f, 0.036f, 0.96f));
        }
        private static void TintDarkPanel(Transform panel)
        {
            RiftPulseTextureFactory.ApplyPanelBackgrounds(
                panel, new Color(0.008f, 0.018f, 0.036f, 0.96f));
        }
        private void ApplyMainMenuBackdrop()
        {
            if (_riftPulseRoot == null) return;
            var rootRect = _riftPulseRoot.GetComponent<RectTransform>();
            if (rootRect == null) return;

            var existing = rootRect.Find("RiftPulse Main Menu Texture");
            var backgroundObject = existing != null ? existing.gameObject : null;
            if (backgroundObject == null)
            {
                backgroundObject = new GameObject(
                    "RiftPulse Main Menu Texture",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image),
                    typeof(LayoutElement));
                var rect = backgroundObject.GetComponent<RectTransform>();
                rect.SetParent(rootRect, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(-1.5f, -1.5f);
                rect.offsetMax = new Vector2(1.5f, 1.5f);
                rect.localScale = Vector3.one;
                var layout = backgroundObject.GetComponent<LayoutElement>();
                layout.ignoreLayout = true;
                rect.SetAsFirstSibling();
            }

            var background = backgroundObject.GetComponent<Image>();
            background.enabled = true;
            background.sprite = RiftPulseTextureFactory.GetMainMenuBackgroundSprite();
            background.type = Image.Type.Simple;
            background.color = Color.white;
            background.raycastTarget = false;
            background.preserveAspect = false;
            var uiMaterial = RiftPulseTextureFactory.GetUiMaterial();
            if (uiMaterial != null) background.material = uiMaterial;
            background.SetAllDirty();
            Debug.Log("[RiftPulse] Main menu is using its dedicated navy/cyan texture backdrop.");
        }
        private static void TintButton(Button button, Color color)
        {
            if (button == null) return;
            // Keep the actual selectable graphic visible and raycastable in PCVR.
            var target = button.targetGraphic;
            if (target != null)
            {
                target.raycastTarget = true;
                ApplyUiGraphicColor(target, color);
            }

            var image = button.GetComponent<Image>();
            if (image != null)
            {
                image.raycastTarget = true;
                ApplyUiGraphicColor(image, color);
            }
        }

        private static void StyleOutlinedButtonText(TextMeshProUGUI label)
        {
            label.enabled = true;
            label.color = Color.white;
            label.outlineColor = new Color(0.015f, 0.025f, 0.045f, 1f);
            label.outlineWidth = 0.22f;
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

        private void ApplyInstalledModuleCards()
        {
            var chatInstalled = RiftPulseModuleRegistry.IsInstalled("chat");
            var bsrInstalled = RiftPulseModuleRegistry.IsInstalled("bsr");
            var audioInstalled = RiftPulseModuleRegistry.IsInstalled("audio");
            if (_chatModuleCard != null) _chatModuleCard.gameObject.SetActive(chatInstalled);
            if (_bsrModuleCard != null) _bsrModuleCard.gameObject.SetActive(bsrInstalled);
            if (_audioModuleCard != null) _audioModuleCard.gameObject.SetActive(audioInstalled);

            var available = (chatInstalled ? 1 : 0) + (bsrInstalled ? 1 : 0) + (audioInstalled ? 1 : 0);
            if (_moduleCards != null)
            {
                var layout = _moduleCards.GetComponent<HorizontalLayoutGroup>();
                if (layout != null)
                {
                    layout.childControlWidth = true;
                    layout.childForceExpandWidth = available > 0;
                    layout.childControlHeight = true;
                }
                var element = _moduleCards.GetComponent<LayoutElement>();
                if (element != null)
                {
                    element.minWidth = available == 0 ? 0f : 26f * available;
                    element.preferredWidth = available == 0 ? 0f : 26f * available;
                }
            }

            if (available == 0 && _statusText != null)
                _statusText.text = "Install at least one RiftPulse module beside Core to enable its module card.";
        }

        protected override void OnDestroy()
        {
            RiftPulseModuleRegistry.ModulesChanged -= ApplyInstalledModuleCards;
        }
        private void RefreshUi()
        {
            ApplyInstalledModuleCards();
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

            // Status and plan labels change after pairing. Re-measure their wrapped
            // heights whenever text changes so they cannot collide with the next row.
            RiftPulseSettingsLayout.FitTextHeights(_deviceLinkColumn, 3.6f, 13f);
            RiftPulseSettingsLayout.FitTextHeights(_moduleHub, 3.6f, 12f);
        }

        internal void SetAccountPlanStatus(string status)
        {
            AccountPlanStatus = CompactStatus(status, 40);
            if (_accountPlanStatusText != null) _accountPlanStatusText.text = AccountPlanStatus;
            if (_mainTitleText != null) _mainTitleText.text = AccountPlanStatus.IndexOf("PREMIUM", StringComparison.OrdinalIgnoreCase) >= 0 ? "RIFTPULSE  /  PREMIUM" : "RIFTPULSE";
            RiftPulseSettingsLayout.FitTextHeights(_deviceLinkColumn, 3.6f, 13f);
            RiftPulseSettingsLayout.FitTextHeights(_moduleHub, 3.6f, 12f);
        }

        private bool _hasPairedThisSession;
        internal bool IsDevicePaired => _hasPairedThisSession;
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
                if (RiftPulseModuleRegistry.Chat != null) RiftPulseModuleRegistry.Chat.ApplyEnabledState();
                if (RiftPulseModuleRegistry.Bsr != null) RiftPulseModuleRegistry.Bsr.SetModuleEnabled(_bsrPreviewEnabled);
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
            try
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
            catch (Exception exception)
            {
                ModulePreviewStatus = "Chat setting could not be changed: " + CompactStatus(exception.Message, 64);
                RefreshUi();
                Debug.LogWarning("[RiftPulse] Chat module toggle failed: " + exception.Message);
            }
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
            try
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
            catch (Exception exception)
            {
                ModulePreviewStatus = "BSR setting could not be changed: " + CompactStatus(exception.Message, 64);
                RefreshUi();
                Debug.LogWarning("[RiftPulse] BSR module toggle failed: " + exception.Message);
            }
        }
        internal static string BsrCommand = "!BSR";
        internal static float BsrRequesterCooldownSeconds = 30f;
        internal static float BsrQueueLimit = 10f;

        static RiftPulsePairingViewController()
        {
            var saved = RiftPulsePcvrConfigStore.GetBsrSettings();
            BsrCommand = saved.command;
            BsrRequesterCooldownSeconds = saved.requesterCooldownSeconds;
            BsrQueueLimit = saved.queueLimit;
        }

        internal async Task SaveBsrConfiguration()
        {
            var commandBody = Regex.Replace(BsrCommand ?? "BSR", "[^a-zA-Z0-9_-]", "");
            if (commandBody.Length > 19) commandBody = commandBody.Substring(0, 19);
            var command = commandBody.Length == 0 ? "!BSR" : "!" + commandBody;
            BsrCommand = command;
            var cooldown = Math.Max(0, Math.Min(30, (int)Math.Round(BsrRequesterCooldownSeconds)));
            var limit = Math.Max(1, Math.Min(10, (int)Math.Round(BsrQueueLimit)));
            RiftPulsePcvrConfigStore.SaveBsrSettings(command, cooldown, limit);
            if (!_hasPairedThisSession) { ModulePreviewStatus = "BSR settings saved locally. Pair this installation to sync them to your RiftPulse account."; RefreshUi(); return; }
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
                if (moduleKey == "tts-sound-alerts" && RiftPulseModuleRegistry.Audio != null) RiftPulseModuleRegistry.Audio.RefreshNow();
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
                        var bsrSettingsChanged = false;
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
                            bsrSettingsChanged |= !string.Equals(BsrCommand, value, StringComparison.Ordinal);
                            anySettingChanged |= !string.Equals(BsrCommand, value, StringComparison.Ordinal);
                            BsrCommand = value;
                        }
                        if (cooldownMatch.Success)
                        {
                            var value = Math.Max(0, Math.Min(30, int.Parse(cooldownMatch.Groups[1].Value)));
                            bsrSettingsChanged |= Math.Abs(BsrRequesterCooldownSeconds - value) > 0.01f;
                            anySettingChanged |= Math.Abs(BsrRequesterCooldownSeconds - value) > 0.01f;
                            BsrRequesterCooldownSeconds = value;
                        }
                        if (limitMatch.Success)
                        {
                            var value = Math.Max(1, Math.Min(10, int.Parse(limitMatch.Groups[1].Value)));
                            bsrSettingsChanged |= Math.Abs(BsrQueueLimit - value) > 0.01f;
                            anySettingChanged |= Math.Abs(BsrQueueLimit - value) > 0.01f;
                            BsrQueueLimit = value;
                        }

                        if (moduleFlagsChanged) SaveModulePreviewSettings();
                        if (bsrSettingsChanged)
                            RiftPulsePcvrConfigStore.SaveBsrSettings(BsrCommand, BsrRequesterCooldownSeconds, BsrQueueLimit);
                        if (audioModuleChanged && RiftPulseModuleRegistry.Audio != null) RiftPulseModuleRegistry.Audio.RefreshNow();
                        if (!quiet || anySettingChanged)
                        {
                            ChatToggleLabel = _chatPreviewEnabled ? "CHAT MODULE: ON (ACCOUNT SYNCED)" : "CHAT MODULE: OFF (ACCOUNT SYNCED)";
                            BsrToggleLabel = _bsrPreviewEnabled ? "SONG REQUEST" : "SONG REQUEST DISABLED";
                            AudioToggleLabel = _audioPreviewEnabled ? "TTS / SOUND ALERTS" : "TTS / SOUND ALERTS DISABLED";
                            ModulePreviewStatus = "Website module settings synced.";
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
            PairingCode = "-----";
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
            if (RiftPulseModuleRegistry.Audio != null) RiftPulseModuleRegistry.Audio.RefreshNow();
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
            try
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
            catch (Exception exception)
            {
                ModulePreviewStatus = "Audio setting could not be changed: " + CompactStatus(exception.Message, 64);
                RefreshUi();
                Debug.LogWarning("[RiftPulse] Audio module toggle failed: " + exception.Message);
            }
        }

        [UIAction("open-twitch-color-picker")]
        public void OpenTwitchColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("twitch");

        [UIAction("open-tiktok-color-picker")]
        public void OpenTikTokColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("tiktok");

        [UIAction("open-youtube-color-picker")]
        public void OpenYouTubeColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("youtube");

        [UIAction("move-chat-panel")]
        public void MoveChatPanel()
        {
            RiftPulseModuleRegistry.Chat!.Recenter();
            ModulePreviewStatus = "Chat panel re-centered in front of you. Fine-tune it in Display Settings.";
            RefreshUi();
        }
        [UIAction("open-chat-panel")]
        public void OpenChatPanel()
        {
            if (!RiftPulseModuleRegistry.TryOpenPanel("chat"))
                ModulePreviewStatus = "Live Chat is not installed.";
            else
                ModulePreviewStatus = "Floating Chat panel opened.";
            RefreshUi();
        }
        [UIAction("open-bsr-settings")]
        public void OpenBsrSettings()
        {
            if (!RiftPulseModuleRegistry.TryOpenSettings("bsr")) ModulePreviewStatus = "Song Requests is not installed.";
            RefreshUi();
        }

        [UIAction("open-bsr-panel")]
        public void OpenBsrPanel()
        {
            if (!RiftPulseModuleRegistry.TryOpenPanel("bsr")) ModulePreviewStatus = "Song Requests is not installed.";
            else ModulePreviewStatus = "Song request queue opened. Select a request to approve or remove it.";
            RefreshUi();
        }
        [UIAction("recenter-bsr-panel")]
        public void RecenterBsrPanel()
        {
            if (!RiftPulseModuleRegistry.TryRecenter("bsr")) ModulePreviewStatus = "Song Requests is not installed.";
            else ModulePreviewStatus = "Song request panel re-centered in front of you.";
            RefreshUi();
        }

        [UIAction("open-chat-settings")]
        public void OpenChatPanelSettings()
        {
            if (!RiftPulseModuleRegistry.TryOpenSettings("chat")) ModulePreviewStatus = "Live Chat is not installed.";
            RefreshUi();
        }

        [UIAction("open-chat-module-settings")]
        public void OpenChatModuleSettings()
        {
            if (!RiftPulseModuleRegistry.TryOpenSettings("chat")) ModulePreviewStatus = "Live Chat is not installed.";
            RefreshUi();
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
        internal static void Apply(Transform? root)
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

            // ScrollRect is optional: compact Chat and BSR settings are deliberately
            // rendered as single-screen layouts. Longer Audio settings retain the
            // native BSML curved scroll container.
            var scroll = root.GetComponentInParent<ScrollRect>();
            var compactSingleScreen = scroll == null;
            if (group != null && compactSingleScreen) group.spacing = 1f;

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

            // Settings pages use nested section cards. Walk the complete
            // hierarchy so sliders inside those cards receive the same row
            // sizing as direct children; otherwise BSML compresses labels and
            // controls into overlapping rows.
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child == root) continue;
                var name = child.name ?? "";
                if (name.IndexOf("slider", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("string", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var layout = child.GetComponent<LayoutElement>();
                    if (layout == null) layout = child.gameObject.AddComponent<LayoutElement>();
                    layout.minHeight = compactSingleScreen ? 5.8f : 7.5f;
                    layout.preferredHeight = compactSingleScreen ? 5.8f : 7.5f;
                    layout.flexibleHeight = 0f;
                    layout.minWidth = 112f;
                    layout.flexibleWidth = 1f;
                    foreach (var label in child.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        label.enableAutoSizing = true;
                        label.fontSizeMin = 1.8f;
                        label.fontSizeMax = 2.8f;
                        label.enableWordWrapping = false;
                        label.overflowMode = TextOverflowModes.Ellipsis;
                    }
                }
            }

            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                var buttonLayout = button.GetComponent<LayoutElement>();
                if (buttonLayout == null) buttonLayout = button.gameObject.AddComponent<LayoutElement>();
                if (buttonLayout.preferredHeight <= 0f)
                    buttonLayout.preferredHeight = compactSingleScreen ? 5.5f : 6.5f;
                buttonLayout.minHeight = Mathf.Max(buttonLayout.minHeight, compactSingleScreen ? 4.8f : 5.5f);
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

        internal static void FitTextHeights(Transform root, float minimumHeight = 4f, float maximumHeight = 12f)
        {
            if (root == null) return;
            var rootRect = root as RectTransform;
            if (rootRect == null) return;

            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
            foreach (var label in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (label == null || !label.gameObject.activeInHierarchy) continue;
                // Buttons have an explicit fixed control height and single-line labels.
                if (label.GetComponentInParent<Button>() != null) continue;
                var rect = label.rectTransform;
                var width = rect != null ? rect.rect.width : 0f;
                if (width < 4f && rect != null && rect.parent is RectTransform parentRect)
                    width = parentRect.rect.width - 1f;
                if (width < 4f) continue;

                label.enableWordWrapping = true;
                label.overflowMode = TextOverflowModes.Ellipsis;
                var content = label.text ?? string.Empty;
                var preferred = string.IsNullOrWhiteSpace(content)
                    ? Vector2.zero
                    : label.GetPreferredValues(content, width, 1000f);
                var measuredHeight = string.IsNullOrWhiteSpace(content)
                    ? 0.1f
                    : Mathf.Clamp(preferred.y + 0.8f, minimumHeight, maximumHeight);
                var layout = label.GetComponent<LayoutElement>();
                if (layout == null) layout = label.gameObject.AddComponent<LayoutElement>();
                layout.minHeight = measuredHeight;
                layout.preferredHeight = measuredHeight;
                layout.flexibleHeight = 0f;
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
        }

        internal static void StyleRows(Transform root, float rowHeight = 8f, float maxFontSize = 2.35f)
        {
            if (root == null) return;
            foreach (Transform child in root)
            {
                var name = child.name ?? "";
                if (name.IndexOf("slider", StringComparison.OrdinalIgnoreCase) < 0 &&
                    name.IndexOf("string", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var layout = child.GetComponent<LayoutElement>();
                if (layout == null) layout = child.gameObject.AddComponent<LayoutElement>();
                layout.minHeight = rowHeight;
                layout.preferredHeight = rowHeight;
                layout.flexibleHeight = 0f;
                layout.minWidth = 112f;
                layout.flexibleWidth = 1f;
                foreach (var label in child.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 1.45f;
                    label.fontSizeMax = maxFontSize;
                    label.enableWordWrapping = false;
                    label.overflowMode = TextOverflowModes.Ellipsis;
                }
            }
            var rect = root as RectTransform;
            if (rect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }

        private static ScrollRect? CreateScrollViewport(Transform root, RectTransform rootRect)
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

        [UIComponent("reverseChatOrderButton")]
        private Button _reverseChatOrderButton = null!;
        private TextMeshProUGUI? _reverseChatOrderButtonText;

        [UIComponent("platformOriginButton")]
        private Button _platformOriginButton = null!;
        private TextMeshProUGUI? _platformOriginButtonText;

        [UIComponent("chatEnabledToggle")] private Button _chatEnabledToggle = null!;
        [UIComponent("alignFloorToggle")] private Button _alignFloorToggle = null!;
        [UIComponent("lockIconToggle")] private Button _lockIconToggle = null!;
        [UIComponent("followRotationToggle")] private Button _followRotationToggle = null!;
        [UIComponent("viewerCountToggle")] private Button _viewerCountToggle = null!;
        [UIComponent("followEventsToggle")] private Button _followEventsToggle = null!;
        [UIComponent("subscriptionEventsToggle")] private Button _subscriptionEventsToggle = null!;
        [UIComponent("bitsEventsToggle")] private Button _bitsEventsToggle = null!;
        [UIComponent("channelPointsToggle")] private Button _channelPointsToggle = null!;
        [UIComponent("viewerCommandsToggle")] private Button _viewerCommandsToggle = null!;
        [UIComponent("broadcasterCommandsToggle")] private Button _broadcasterCommandsToggle = null!;

        [UIComponent("chatWidthValue")] private TextMeshProUGUI _chatWidthValue = null!;
        [UIComponent("chatHeightValue")] private TextMeshProUGUI _chatHeightValue = null!;
        [UIComponent("chatXValue")] private TextMeshProUGUI _chatXValue = null!;
        [UIComponent("chatYValue")] private TextMeshProUGUI _chatYValue = null!;
        [UIComponent("chatZValue")] private TextMeshProUGUI _chatZValue = null!;
        [UIComponent("chatPitchValue")] private TextMeshProUGUI _chatPitchValue = null!;
        [UIComponent("chatYawValue")] private TextMeshProUGUI _chatYawValue = null!;
        [UIComponent("chatRollValue")] private TextMeshProUGUI _chatRollValue = null!;
        [UIComponent("chatFontValue")] private TextMeshProUGUI _chatFontValue = null!;
        [UIComponent("chatPaddingValue")] private TextMeshProUGUI _chatPaddingValue = null!;
        [UIComponent("moderationKeysLabel")] private TextMeshProUGUI _moderationKeysLabel = null!;

        [UIAction("#post-parse")]
        public void OnPostParse()
        {
            Debug.Log("[RiftPulse] Chat settings view parsed; root bound=" + (_settingsRoot != null));
            RiftPulseSettingsLayout.Apply(_settingsRoot);
            if (_settingsRoot != null) RiftPulseTextureFactory.ApplyPanelBackgrounds(_settingsRoot, new Color(0.008f, 0.018f, 0.036f, 0.96f));
            RefreshProfileLabel();
            _nameColorModeButtonText = _nameColorModeButton != null ? _nameColorModeButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            RefreshNameColorModeLabel();
            _reverseChatOrderButtonText = _reverseChatOrderButton != null ? _reverseChatOrderButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            _platformOriginButtonText = _platformOriginButton != null ? _platformOriginButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            RefreshDisplayOptionLabels();
            RefreshChatSettingsValues();
            RefreshFeatureLabels();
        }

        private static void SetButtonLabel(Button button, string label)
        {
            if (button == null) return;
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            if (text != null) text.text = label;
        }

        private void RefreshChatSettingsValues()
        {
            if (_chatWidthValue != null) _chatWidthValue.text = RiftPulseModuleRegistry.Chat!.Width.ToString("0");
            if (_chatHeightValue != null) _chatHeightValue.text = RiftPulseModuleRegistry.Chat!.Height.ToString("0");
            if (_chatXValue != null) _chatXValue.text = RiftPulseModuleRegistry.Chat!.X.ToString("0.00");
            if (_chatYValue != null) _chatYValue.text = RiftPulseModuleRegistry.Chat!.Y.ToString("0.00");
            if (_chatZValue != null) _chatZValue.text = RiftPulseModuleRegistry.Chat!.Z.ToString("0.00");
            if (_chatPitchValue != null) _chatPitchValue.text = RiftPulseModuleRegistry.Chat!.RotationX.ToString("0");
            if (_chatYawValue != null) _chatYawValue.text = RiftPulseModuleRegistry.Chat!.RotationY.ToString("0");
            if (_chatRollValue != null) _chatRollValue.text = RiftPulseModuleRegistry.Chat!.RotationZ.ToString("0");
            if (_chatFontValue != null) _chatFontValue.text = RiftPulseModuleRegistry.Chat!.TextSize.ToString("0.00");
            if (_chatPaddingValue != null) _chatPaddingValue.text = RiftPulseModuleRegistry.Chat!.Padding.ToString("0.00");
            if (_moderationKeysLabel != null)
                _moderationKeysLabel.text = "PROTECTED COMMANDS: " + string.Join("  ", RiftPulseModuleRegistry.Chat!.ModerationKeys);
        }

        private void RefreshFeatureLabels()
        {
            SetButtonLabel(_chatEnabledToggle, "CHAT: " + (RiftPulseModuleRegistry.Chat!.GetFeature("Enabled") ? "ON" : "OFF"));
            SetButtonLabel(_alignFloorToggle, "ALIGN WITH FLOOR: " + (RiftPulseModuleRegistry.Chat!.GetFeature("AlignWithFloor") ? "ON" : "OFF"));
            SetButtonLabel(_lockIconToggle, "LOCK ICON: " + (RiftPulseModuleRegistry.Chat!.GetFeature("ShowLockIcon") ? "ON" : "OFF"));
            SetButtonLabel(_followRotationToggle, "FOLLOW ROTATION: " + (RiftPulseModuleRegistry.Chat!.GetFeature("FollowEnvironementRotation") ? "ON" : "OFF"));
            SetButtonLabel(_viewerCountToggle, "VIEWER COUNT: " + (RiftPulseModuleRegistry.Chat!.GetFeature("ShowViewerCount") ? "ON" : "OFF"));
            SetButtonLabel(_followEventsToggle, "FOLLOWS: " + (RiftPulseModuleRegistry.Chat!.GetFeature("ShowFollowEvents") ? "ON" : "OFF"));
            SetButtonLabel(_subscriptionEventsToggle, "SUBS: " + (RiftPulseModuleRegistry.Chat!.GetFeature("ShowSubscriptionEvents") ? "ON" : "OFF"));
            SetButtonLabel(_bitsEventsToggle, "BITS: " + (RiftPulseModuleRegistry.Chat!.GetFeature("ShowBitsCheeringEvents") ? "ON" : "OFF"));
            SetButtonLabel(_channelPointsToggle, "CHANNEL POINTS: " + (RiftPulseModuleRegistry.Chat!.GetFeature("ShowChannelPointsEvent") ? "ON" : "OFF"));
            SetButtonLabel(_viewerCommandsToggle, "FILTER VIEWER COMMANDS: " + (RiftPulseModuleRegistry.Chat!.GetFeature("FilterViewersCommands") ? "ON" : "OFF"));
            SetButtonLabel(_broadcasterCommandsToggle, "FILTER BROADCASTER COMMANDS: " + (RiftPulseModuleRegistry.Chat!.GetFeature("FilterBroadcasterCommands") ? "ON" : "OFF"));
        }

        private void ToggleFeature(string feature)
        {
            RiftPulseModuleRegistry.Chat!.SetFeature(feature, !RiftPulseModuleRegistry.Chat!.GetFeature(feature));
            RefreshFeatureLabels();
        }

        private void AdjustChatValue(string key, float amount)
        {
            switch (key)
            {
                case "x": RiftPulseModuleRegistry.Chat!.SetX(RiftPulseModuleRegistry.Chat!.X + amount); break;
                case "y": RiftPulseModuleRegistry.Chat!.SetY(RiftPulseModuleRegistry.Chat!.Y + amount); break;
                case "z": RiftPulseModuleRegistry.Chat!.SetZ(RiftPulseModuleRegistry.Chat!.Z + amount); break;
                case "width": RiftPulseModuleRegistry.Chat!.SetWidth(RiftPulseModuleRegistry.Chat!.Width + amount); break;
                case "height": RiftPulseModuleRegistry.Chat!.SetHeight(RiftPulseModuleRegistry.Chat!.Height + amount); break;
                case "pitch": RiftPulseModuleRegistry.Chat!.SetRotationX(RiftPulseModuleRegistry.Chat!.RotationX + amount); break;
                case "yaw": RiftPulseModuleRegistry.Chat!.SetRotationY(RiftPulseModuleRegistry.Chat!.RotationY + amount); break;
                case "roll": RiftPulseModuleRegistry.Chat!.SetRotationZ(RiftPulseModuleRegistry.Chat!.RotationZ + amount); break;
                case "font": RiftPulseModuleRegistry.Chat!.SetTextSize(RiftPulseModuleRegistry.Chat!.TextSize + amount); break;
                case "padding": RiftPulseModuleRegistry.Chat!.SetPadding(RiftPulseModuleRegistry.Chat!.Padding + amount); break;
            }
            RefreshChatSettingsValues();
        }

        private void RefreshDisplayOptionLabels()
        {
            if (_reverseChatOrderButtonText != null)
                _reverseChatOrderButtonText.text = "REVERSE CHAT ORDER: " + (RiftPulseModuleRegistry.Chat!.ReverseChatOrder ? "ON" : "OFF");
            if (_platformOriginButtonText != null)
                _platformOriginButtonText.text = "SHOW PLATFORM ORIGIN: " + (RiftPulseModuleRegistry.Chat!.ShowPlatformOriginColor ? "ON" : "OFF");
        }

        private void RefreshProfileLabel()
        {
            if (_chatProfileLabel != null)
                _chatProfileLabel.text = RiftPulseModuleRegistry.Chat!.EditingGameplayProfile
                    ? "EDITING: IN-GAME PROFILE" : "EDITING: LOBBY PROFILE";
        }

        private void RefreshNameColorModeLabel()
        {
            if (_nameColorModeButtonText != null)
                _nameColorModeButtonText.text = "NAME COLORS: " + RiftPulseModuleRegistry.Chat!.NameColorModeLabel;
        }

        private void SelectProfile(bool gameplay)
        {
            RiftPulseModuleRegistry.Chat!.SelectSettingsProfile(gameplay);
            RefreshProfileLabel();
            RefreshChatSettingsValues();
            NotifyPropertyChanged(nameof(PanelWidth));
            NotifyPropertyChanged(nameof(PanelHeight));
        }

        [UIAction("edit-lobby-profile")]
        public void EditLobbyProfile() => SelectProfile(false);

        [UIAction("move-chat-panel")]
        public void MoveChatPanel()
        {
            RiftPulseModuleRegistry.Chat!.Recenter();
        }

        [UIAction("chat-x-minus")] public void ChatXMinus() => AdjustChatValue("x", -0.05f);
        [UIAction("chat-x-plus")] public void ChatXPlus() => AdjustChatValue("x", 0.05f);
        [UIAction("chat-y-minus")] public void ChatYMinus() => AdjustChatValue("y", -0.05f);
        [UIAction("chat-y-plus")] public void ChatYPlus() => AdjustChatValue("y", 0.05f);
        [UIAction("chat-z-minus")] public void ChatZMinus() => AdjustChatValue("z", -0.05f);
        [UIAction("chat-z-plus")] public void ChatZPlus() => AdjustChatValue("z", 0.05f);
        [UIAction("chat-width-minus")] public void ChatWidthMinus() => AdjustChatValue("width", -2f);
        [UIAction("chat-width-plus")] public void ChatWidthPlus() => AdjustChatValue("width", 2f);
        [UIAction("chat-height-minus")] public void ChatHeightMinus() => AdjustChatValue("height", -2f);
        [UIAction("chat-height-plus")] public void ChatHeightPlus() => AdjustChatValue("height", 2f);
        [UIAction("chat-pitch-minus")] public void ChatPitchMinus() => AdjustChatValue("pitch", -1f);
        [UIAction("chat-pitch-plus")] public void ChatPitchPlus() => AdjustChatValue("pitch", 1f);
        [UIAction("chat-yaw-minus")] public void ChatYawMinus() => AdjustChatValue("yaw", -1f);
        [UIAction("chat-yaw-plus")] public void ChatYawPlus() => AdjustChatValue("yaw", 1f);
        [UIAction("chat-roll-minus")] public void ChatRollMinus() => AdjustChatValue("roll", -1f);
        [UIAction("chat-roll-plus")] public void ChatRollPlus() => AdjustChatValue("roll", 1f);
        [UIAction("chat-font-minus")] public void ChatFontMinus() => AdjustChatValue("font", -0.1f);
        [UIAction("chat-font-plus")] public void ChatFontPlus() => AdjustChatValue("font", 0.1f);
        [UIAction("chat-padding-minus")] public void ChatPaddingMinus() => AdjustChatValue("padding", -0.5f);
        [UIAction("chat-padding-plus")] public void ChatPaddingPlus() => AdjustChatValue("padding", 0.5f);

        [UIAction("toggle-chat-enabled")] public void ToggleChatEnabled() => ToggleFeature("Enabled");
        [UIAction("toggle-align-floor")] public void ToggleAlignFloor() => ToggleFeature("AlignWithFloor");
        [UIAction("toggle-lock-icon")] public void ToggleLockIcon() => ToggleFeature("ShowLockIcon");
        [UIAction("toggle-follow-rotation")] public void ToggleFollowRotation() => ToggleFeature("FollowEnvironementRotation");
        [UIAction("toggle-viewer-count")] public void ToggleViewerCount() => ToggleFeature("ShowViewerCount");
        [UIAction("toggle-follow-events")] public void ToggleFollowEvents() => ToggleFeature("ShowFollowEvents");
        [UIAction("toggle-subscription-events")] public void ToggleSubscriptionEvents() => ToggleFeature("ShowSubscriptionEvents");
        [UIAction("toggle-bits-events")] public void ToggleBitsEvents() => ToggleFeature("ShowBitsCheeringEvents");
        [UIAction("toggle-channel-points")] public void ToggleChannelPoints() => ToggleFeature("ShowChannelPointsEvent");
        [UIAction("toggle-viewer-commands")] public void ToggleViewerCommands() => ToggleFeature("FilterViewersCommands");
        [UIAction("toggle-broadcaster-commands")] public void ToggleBroadcasterCommands() => ToggleFeature("FilterBroadcasterCommands");

        [UIAction("edit-game-profile")]
        public void EditGameProfile() => SelectProfile(true);

        [UIValue("panel-width")]
        public float PanelWidth
        {
            get => RiftPulseModuleRegistry.Chat!.Width;
            set => RiftPulseModuleRegistry.Chat!.SetWidth(value);
        }

        [UIValue("panel-height")]
        public float PanelHeight
        {
            get => RiftPulseModuleRegistry.Chat!.Height;
            set => RiftPulseModuleRegistry.Chat!.SetHeight(value);
        }

        [UIValue("panel-text-size")]
        public float PanelTextSize
        {
            get => RiftPulseModuleRegistry.Chat!.TextSize;
            set => RiftPulseModuleRegistry.Chat!.SetTextSize(value);
        }

        [UIValue("panel-padding")]
        public float PanelPadding
        {
            get => RiftPulseModuleRegistry.Chat!.Padding;
            set => RiftPulseModuleRegistry.Chat!.SetPadding(value);
        }

        [UIValue("twitch-red")]
        public float TwitchRed { get => RiftPulseModuleRegistry.Chat!.TwitchColor.r; set => RiftPulseModuleRegistry.Chat!.SetTwitchR(value); }
        [UIValue("twitch-green")]
        public float TwitchGreen { get => RiftPulseModuleRegistry.Chat!.TwitchColor.g; set => RiftPulseModuleRegistry.Chat!.SetTwitchG(value); }
        [UIValue("twitch-blue")]
        public float TwitchBlue { get => RiftPulseModuleRegistry.Chat!.TwitchColor.b; set => RiftPulseModuleRegistry.Chat!.SetTwitchB(value); }
        [UIValue("tiktok-red")]
        public float TikTokRed { get => RiftPulseModuleRegistry.Chat!.TikTokColor.r; set => RiftPulseModuleRegistry.Chat!.SetTikTokR(value); }
        [UIValue("tiktok-green")]
        public float TikTokGreen { get => RiftPulseModuleRegistry.Chat!.TikTokColor.g; set => RiftPulseModuleRegistry.Chat!.SetTikTokG(value); }
        [UIValue("tiktok-blue")]
        public float TikTokBlue { get => RiftPulseModuleRegistry.Chat!.TikTokColor.b; set => RiftPulseModuleRegistry.Chat!.SetTikTokB(value); }
        [UIValue("youtube-red")]
        public float YouTubeRed { get => RiftPulseModuleRegistry.Chat!.YouTubeColor.r; set => RiftPulseModuleRegistry.Chat!.SetYouTubeR(value); }
        [UIValue("youtube-green")]
        public float YouTubeGreen { get => RiftPulseModuleRegistry.Chat!.YouTubeColor.g; set => RiftPulseModuleRegistry.Chat!.SetYouTubeG(value); }
        [UIValue("youtube-blue")]
        public float YouTubeBlue { get => RiftPulseModuleRegistry.Chat!.YouTubeColor.b; set => RiftPulseModuleRegistry.Chat!.SetYouTubeB(value); }

        [UIAction("chat-text-small")]
        public void SetChatTextSmall() => RiftPulseModuleRegistry.Chat!.SetTextSize(2.3f);
        [UIAction("chat-text-normal")]
        public void SetChatTextNormal() => RiftPulseModuleRegistry.Chat!.SetTextSize(3.5f);
        [UIAction("chat-text-big")]
        public void SetChatTextBig() => RiftPulseModuleRegistry.Chat!.SetTextSize(4.8f);

        [UIAction("toggle-name-color-mode")]
        public void ToggleNameColorMode()
        {
            RiftPulseModuleRegistry.Chat!.ToggleNameColorMode();
            RefreshNameColorModeLabel();
        }

        [UIAction("open-twitch-color-picker")]
        public void OpenTwitchColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("twitch");

        [UIAction("open-tiktok-color-picker")]
        public void OpenTikTokColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("tiktok");

        [UIAction("open-youtube-color-picker")]
        public void OpenYouTubeColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("youtube");

        [UIAction("open-background-color-picker")]
        public void OpenBackgroundColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("display-background");

        [UIAction("open-highlight-color-picker")]
        public void OpenHighlightColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("display-highlight");

        [UIAction("open-text-color-picker")]
        public void OpenTextColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("display-text");

        [UIAction("open-ping-color-picker")]
        public void OpenPingColorPicker() => RiftPulseModuleRegistry.Chat!.ShowColorPicker("display-ping");

        [UIAction("toggle-reverse-chat-order")]
        public void ToggleReverseChatOrder()
        {
            RiftPulseModuleRegistry.Chat!.ToggleReverseChatOrder();
            RefreshDisplayOptionLabels();
        }

        [UIAction("toggle-platform-origin-color")]
        public void TogglePlatformOriginColor()
        {
            RiftPulseModuleRegistry.Chat!.TogglePlatformOriginColor();
            RefreshDisplayOptionLabels();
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
                SetTitle("RiftPulse Chat");
                showBackButton = true;
            }
            if (addedToHierarchy)
            {
                RiftPulseModuleRegistry.Chat!.BeginSettingsEdit();
                ProvideInitialViewControllers(_settingsView);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseModuleRegistry.Chat!.EndSettingsEdit();
            RiftPulseFlowCoordinator.CloseChatPanelSettings(this);
        }
    }

    [ViewDefinition("RiftPulse.Pcvr.chatmodulesettings.bsml")]
    public sealed class RiftPulseChatModuleSettingsViewController : BSMLAutomaticViewController
    {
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
        public void OnPostParse()
        {
            Debug.Log("[RiftPulse] BSR settings view parsed; root bound=" + (_settingsRoot != null));
            RiftPulseSettingsLayout.Apply(_settingsRoot);
            if (_settingsRoot != null) RiftPulseTextureFactory.ApplyPanelBackgrounds(_settingsRoot, new Color(0.008f, 0.018f, 0.036f, 0.96f));
            RefreshProfileLabel();
        }

        private void RefreshProfileLabel()
        {
            if (_bsrProfileLabel != null)
                _bsrProfileLabel.text = RiftPulseModuleRegistry.Bsr!.EditingGameplayProfile
                    ? "EDITING: IN-GAME PROFILE" : "EDITING: LOBBY PROFILE";
        }

        private void SelectProfile(bool gameplay)
        {
            RiftPulseModuleRegistry.Bsr!.SelectPlacementProfile(gameplay);
            RefreshProfileLabel();
            NotifyPropertyChanged(nameof(PanelWidth));
            NotifyPropertyChanged(nameof(PanelHeight));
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

        [UIValue("bsr-panel-width")]
        public float PanelWidth { get => RiftPulseModuleRegistry.Bsr!.PanelWidth; set => RiftPulseModuleRegistry.Bsr!.PanelWidth = value; }

        [UIValue("bsr-panel-height")]
        public float PanelHeight { get => RiftPulseModuleRegistry.Bsr!.PanelHeight; set => RiftPulseModuleRegistry.Bsr!.PanelHeight = value; }

        [UIAction("open-bsr-panel")]
        public void OpenQueue() => RiftPulseModuleRegistry.Bsr!.OpenPanel();

        [UIAction("save-bsr-settings")]
        public async void SaveClicked()
        {
            try
            {
                var active = RiftPulseFlowCoordinator.ActivePairingView;
                if (active != null) await active.SaveBsrConfiguration();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] BSR settings save action failed: " + exception.Message);
            }
        }

        [UIAction("recenter-bsr-panel")]
        public void RecenterPanel()
        {
            RiftPulseModuleRegistry.Bsr!.Recenter();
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
                RiftPulseModuleRegistry.Bsr!.BeginPlacementProfileEdit();
                ProvideInitialViewControllers(_settingsView);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            RiftPulseModuleRegistry.Bsr!.EndPlacementProfileEdit();
            RiftPulseFlowCoordinator.CloseBsrSettings(this);
        }
    }
    [ViewDefinition("RiftPulse.Pcvr.moduleSettings.bsml")]
    public sealed class RiftPulseModuleSettingsViewController : BSMLAutomaticViewController
    {
        [UIComponent("moduleSettingsRoot")]
        private Transform _settingsRoot = null!;

        [UIAction("#post-parse")]
        public void OnPostParse()
        {
            Debug.Log("[RiftPulse] Module settings view parsed; root bound=" + (_settingsRoot != null));
            if (_settingsRoot == null) return;
            RiftPulseTextureFactory.ApplyPanelBackgrounds(_settingsRoot, new Color(0.008f, 0.018f, 0.036f, 0.96f));
            var rows = _settingsRoot.GetComponentsInChildren<HorizontalLayoutGroup>(true);
            if (rows.Length > 0)
            {
                var cardsRow = rows[rows.Length - 1];
                cardsRow.spacing = 2f;
                cardsRow.childControlWidth = true;
                cardsRow.childForceExpandWidth = true;
                cardsRow.childControlHeight = true;
                cardsRow.childForceExpandHeight = false;
                foreach (Transform card in cardsRow.transform)
                {
                    var cardLayout = card.GetComponent<LayoutElement>();
                    if (cardLayout == null) cardLayout = card.gameObject.AddComponent<LayoutElement>();
                    cardLayout.minWidth = 25f;
                    cardLayout.preferredWidth = 34f;
                    cardLayout.flexibleWidth = 1f;
                    cardLayout.flexibleHeight = 0f;
                    var cardColumn = card.GetComponent<VerticalLayoutGroup>();
                    if (cardColumn != null)
                    {
                        cardColumn.spacing = 2f;
                        cardColumn.childControlWidth = true;
                        cardColumn.childForceExpandWidth = true;
                        cardColumn.childControlHeight = true;
                        cardColumn.childForceExpandHeight = false;
                    }
                }
            }
            foreach (var label in _settingsRoot.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 1.35f;
                label.fontSizeMax = 3.5f;
                label.enableWordWrapping = true;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.alignment = TextAlignmentOptions.Center;
            }
            if (rows.Length > 0)
            {
                var cardsRow = rows[rows.Length - 1];
                foreach (Transform card in cardsRow.transform)
                {
                    var labels = card.GetComponentsInChildren<TextMeshProUGUI>(true);
                    var textIndex = 0;
                    foreach (var label in labels)
                    {
                        if (label.GetComponentInParent<Button>() != null) continue;
                        var i = textIndex++;
                        label.enableAutoSizing = true;
                        label.fontSizeMin = i == 0 ? 1.6f : 1.2f;
                        label.fontSizeMax = i == 0 ? 3.0f : 1.9f;
                        label.enableWordWrapping = true;
                        label.overflowMode = TextOverflowModes.Ellipsis;
                        label.alignment = TextAlignmentOptions.Center;
                        var labelLayout = label.GetComponent<LayoutElement>();
                        if (labelLayout == null) labelLayout = label.gameObject.AddComponent<LayoutElement>();
                        labelLayout.minWidth = 0f;
                        labelLayout.flexibleWidth = 1f;
                        labelLayout.minHeight = i == 0 ? 5f : 7f;
                        labelLayout.preferredHeight = i == 0 ? 6f : 8f;
                        labelLayout.flexibleHeight = 0f;
                    }
                }
            }
            foreach (var button in _settingsRoot.GetComponentsInChildren<Button>(true))
            {
                var layout = button.GetComponent<LayoutElement>();
                if (layout == null) layout = button.gameObject.AddComponent<LayoutElement>();
                layout.minHeight = 6f;
                layout.preferredHeight = 7f;
                layout.flexibleHeight = 0f;
                var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null)
                {
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 1.25f;
                    label.fontSizeMax = 2.2f;
                    label.enableWordWrapping = false;
                    label.overflowMode = TextOverflowModes.Ellipsis;
                    label.alignment = TextAlignmentOptions.Center;
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_settingsRoot as RectTransform);
            RiftPulseSettingsLayout.FitTextHeights(_settingsRoot, 3.4f, 11f);
        }

        [UIAction("toggle-chat-module")]
        public void ToggleChatModule() => RiftPulseFlowCoordinator.ActivePairingView?.ToggleChatPreview();

        [UIAction("toggle-bsr-module")]
        public void ToggleBsrModule() => RiftPulseFlowCoordinator.ActivePairingView?.ToggleBsrPreview();

        [UIAction("toggle-audio-module")]
        public void ToggleAudioModule() => RiftPulseFlowCoordinator.ActivePairingView?.ToggleAudioModulePreview();

        [UIAction("configure-chat-module")]
        public void ConfigureChatModule() => RiftPulseFlowCoordinator.ShowChatPanelSettings();

        [UIAction("recenter-chat-module")]
        public void RecenterChatModule() => RiftPulseModuleRegistry.Chat!.Recenter();

        [UIAction("configure-bsr-module")]
        public void ConfigureBsrModule() => RiftPulseFlowCoordinator.ShowBsrSettings();

        [UIAction("open-bsr-queue")]
        public void OpenBsrQueue()
        {
            RiftPulseModuleRegistry.Bsr!.Initialize();
            RiftPulseModuleRegistry.Bsr!.OpenPanel();
        }

        [UIAction("recenter-bsr-module")]
        public void RecenterBsrModule() => RiftPulseModuleRegistry.Bsr!.Recenter();

        [UIAction("open-audio-settings")]
        public void OpenAudioSettings() => RiftPulseFlowCoordinator.ShowAudioSettings();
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
            Debug.Log("[RiftPulse] Audio settings view parsed; root bound=" + (_settingsRoot != null));
            RiftPulseSettingsLayout.Apply(_settingsRoot);
            if (_settingsRoot != null) RiftPulseTextureFactory.ApplyPanelBackgrounds(_settingsRoot, new Color(0.008f, 0.018f, 0.036f, 0.96f));
            _ttsToggleText = _ttsToggleButton != null ? _ttsToggleButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            _soundToggleText = _soundToggleButton != null ? _soundToggleButton.GetComponentInChildren<TextMeshProUGUI>() : null;
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            if (_ttsToggleText != null) _ttsToggleText.text = RiftPulseModuleRegistry.Audio!.TtsEnabled ? "DISABLE TTS" : "ENABLE TTS";
            if (_soundToggleText != null) _soundToggleText.text = RiftPulseModuleRegistry.Audio!.SoundAlertsEnabled ? "DISABLE ALERTS" : "ENABLE ALERTS";
        }

        [UIValue("tts-rate")]
        public float TtsRate { get => RiftPulseModuleRegistry.Audio!.TtsRate; set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("tts", "rate", value); }
        [UIValue("tts-pitch")]
        public float TtsPitch { get => RiftPulseModuleRegistry.Audio!.TtsPitch; set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("tts", "pitch", value); }
        [UIValue("tts-volume")]
        public float TtsVolume { get => RiftPulseModuleRegistry.Audio!.TtsVolume; set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("tts", "volume", value); }
        [UIValue("sound-master-volume")]
        public float SoundMasterVolume { get => RiftPulseModuleRegistry.Audio!.SoundMasterVolume; set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value); }
        [UIValue("sound-follow-volume")]
        public float SoundFollowVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("follow"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "follow"); }
        [UIValue("sound-subscription-volume")]
        public float SoundSubscriptionVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("subscription"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "subscription"); }
        [UIValue("sound-gift-volume")]
        public float SoundGiftVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("gift"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "gift"); }
        [UIValue("sound-bits-volume")]
        public float SoundBitsVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("bits"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "bits"); }
        [UIValue("sound-super_chat-volume")]
        public float SoundSuperChatVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("super_chat"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "super_chat"); }
        [UIValue("sound-super_sticker-volume")]
        public float SoundSuperStickerVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("super_sticker"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "super_sticker"); }
        [UIValue("sound-raid-volume")]
        public float SoundRaidVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("raid"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "raid"); }
        [UIValue("sound-like-volume")]
        public float SoundLikeVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("like"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "like"); }
        [UIValue("sound-share-volume")]
        public float SoundShareVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("share"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "share"); }
        [UIValue("sound-member_join-volume")]
        public float SoundMemberJoinVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("member_join"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "member_join"); }
        [UIValue("sound-donation-volume")]
        public float SoundDonationVolume { get => RiftPulseModuleRegistry.Audio!.SoundEventVolume("donation"); set => _ = RiftPulseModuleRegistry.Audio!.SetNumericSettingAsync("soundAlerts", "volume", value, "donation"); }
        [UIAction("toggle-tts")]
        public async void ToggleTts()
        {
            try
            {
                await RiftPulseModuleRegistry.Audio!.SetFeatureEnabledAsync("tts", !RiftPulseModuleRegistry.Audio!.TtsEnabled);
                RefreshLabels();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] TTS toggle failed: " + exception.Message);
            }
        }

        [UIAction("toggle-sound-alerts")]
        public async void ToggleSoundAlerts()
        {
            try
            {
                await RiftPulseModuleRegistry.Audio!.SetFeatureEnabledAsync("soundAlerts", !RiftPulseModuleRegistry.Audio!.SoundAlertsEnabled);
                RefreshLabels();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] Sound-alert toggle failed: " + exception.Message);
            }
        }

        [UIAction("test-subscription")]
        public void TestSubscription() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("subscription");
        [UIAction("test-gift")]
        public void TestGift() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("gift");
        [UIAction("test-bits")]
        public void TestBits() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("bits");
        [UIAction("test-super-chat")]
        public void TestSuperChat() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("super_chat");
        [UIAction("test-super-sticker")]
        public void TestSuperSticker() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("super_sticker");
        [UIAction("test-raid")]
        public void TestRaid() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("raid");
        [UIAction("test-like")]
        public void TestLike() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("like");
        [UIAction("test-share")]
        public void TestShare() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("share");
        [UIAction("test-member-join")]
        public void TestMemberJoin() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("member_join");
        [UIAction("test-donation")]
        public void TestDonation() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("donation");

        [UIAction("test-tts")]
        public void TestTts() => RiftPulseModuleRegistry.Audio!.TestTtsPreview();

        [UIAction("test-follow")]
        public void TestFollow() => RiftPulseModuleRegistry.Audio!.TestSoundPreview("follow");

        [UIAction("download-sounds")]
        public async void DownloadSounds()
        {
            try { await RiftPulseModuleRegistry.Audio!.DownloadAllSoundsAsync(); }
            catch (Exception exception)
            {
                Debug.LogWarning("[RiftPulse] Sound download action failed: " + exception.Message);
            }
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
        internal static bool IsDevicePaired => _activeInstance?._pairingView?.IsDevicePaired == true;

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
            ShowChatPanelSettings();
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
                // The main page needs an explicit title so HMUI lays out its
                // navigation header and the Beat Saber back button consistently.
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
