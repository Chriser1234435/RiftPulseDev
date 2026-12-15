using System;
using BeatSaberMarkupLanguage.FloatingScreen;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RiftPulse.Pcvr
{
    /// <summary>
    /// Compact floating HSV swatch wheel shared by the PCVR and Quest settings
    /// concepts. Each choice is persisted to the selected provider's chat color.
    /// </summary>
    internal static class RiftPulseChatColorPicker
    {
        private static FloatingScreen? _screen;
        private static readonly Color PanelColor = new Color(0.012f, 0.020f, 0.040f, 0.98f);

        internal static void Show(string provider)
        {
            if (string.IsNullOrWhiteSpace(provider)) return;
            _screen?.gameObject.SetActive(false);
            if (_screen != null) UnityEngine.Object.Destroy(_screen.gameObject);
            _screen = null;

            var camera = Camera.main;
            if (camera == null) return;
            var forward = RiftPulseChatPanelPreferences.HorizontalForward(camera.transform);
            // Keep the compact picker at eye height; anchoring it to the floor made
            // the controls appear near the player's feet on room-scale setups.
            var position = camera.transform.position + forward * 1.45f - Vector3.up * 0.15f;
            var rotation = RiftPulseChatPanelPreferences.HorizontalCameraRotation(camera.transform) * Quaternion.Euler(0f, 180f, 0f);
            _screen = FloatingScreen.CreateFloatingScreen(new Vector2(34f, 30f), true, position, rotation, 0f, true);
            if (_screen == null) return;

            _screen.ShowHandle = true;
            _screen.HighlightHandle = true;
            UnityEngine.Object.DontDestroyOnLoad(_screen.gameObject);
            var root = _screen.GetComponent<RectTransform>();
            if (root == null) return;

            var surface = new GameObject("RiftPulse Color Picker Surface", typeof(RectTransform), typeof(Image));
            var surfaceRect = surface.GetComponent<RectTransform>();
            surfaceRect.SetParent(root, false);
            surfaceRect.anchorMin = Vector2.zero;
            surfaceRect.anchorMax = Vector2.one;
            surfaceRect.offsetMin = Vector2.zero;
            surfaceRect.offsetMax = Vector2.zero;
            surfaceRect.SetAsFirstSibling();
            var surfaceImage = surface.GetComponent<Image>();
            RiftPulseTextureFactory.ApplySolidColor(surfaceImage, PanelColor, false);
            surfaceImage.raycastTarget = false;

            var displayTarget = provider.StartsWith("display-", StringComparison.OrdinalIgnoreCase);
            var title = displayTarget ? provider.Substring("display-".Length) : provider;
            CreateLabel(root, title.ToUpperInvariant() + "  /  CHAT COLOR", new Vector2(0f, 11.6f), new Vector2(32f, 3.2f), 2.1f);
            CreateLabel(root, "Choose a hue and shade", new Vector2(0f, 8.8f), new Vector2(32f, 2.2f), 1.5f);

            var radii = new[] { 7.6f, 5.2f, 2.8f };
            var saturations = new[] { 1.0f, 0.72f, 0.42f };
            for (var ring = 0; ring < radii.Length; ring++)
            {
                for (var index = 0; index < 12; index++)
                {
                    var hue = index / 12f;
                    var angle = hue * Mathf.PI * 2f - Mathf.PI * 0.5f;
                    var color = Color.HSVToRGB(hue, saturations[ring], 1f);
                    CreateSwatch(root, provider, color,
                        new Vector2(Mathf.Cos(angle) * radii[ring], Mathf.Sin(angle) * radii[ring] + 0.5f));
                }
            }

            CreateLabel(root, "SELECT A COLOR TO APPLY", new Vector2(0f, -10.5f), new Vector2(32f, 2.4f), 1.4f);
            CreateButton(root, "CANCEL", new Vector2(0f, -13.2f), new Vector2(12f, 2.8f),
                () => Close());
            RiftPulseTextureFactory.ApplyUiMaterialToSubtree(root);
        }

        private static void CreateSwatch(Transform parent, string provider, Color color, Vector2 position)
        {
            var gameObject = new GameObject("RiftPulse Color Swatch", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(3.0f, 3.0f);
            var image = gameObject.GetComponent<Image>();
            RiftPulseTextureFactory.ApplySolidColor(image, color, true);
            image.raycastTarget = true;
            var button = gameObject.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = image;
            button.onClick.AddListener(() =>
            {
                if (provider.StartsWith("display-", StringComparison.OrdinalIgnoreCase))
                    RiftPulseChatPanelPreferences.SetDisplayColor(provider.Substring("display-".Length), color);
                else
                    RiftPulseChatPanelPreferences.SetProviderColor(provider, color);
                Close();
            });
        }

        private static void CreateButton(Transform parent, string label, Vector2 position, Vector2 size, Action action)
        {
            var gameObject = new GameObject("RiftPulse Color Picker " + label, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = gameObject.GetComponent<Image>();
            RiftPulseTextureFactory.ApplySolidColor(image, new Color(0.14f, 0.20f, 0.31f, 1f), true);
            var button = gameObject.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = image;
            button.onClick.AddListener(() => action());
            CreateLabel(rect, label, Vector2.zero, size, 1.5f);
        }

        private static void CreateLabel(Transform parent, string value, Vector2 position, Vector2 size, float fontSize)
        {
            var gameObject = new GameObject("RiftPulse Color Picker Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = gameObject.GetComponent<TextMeshProUGUI>();
            text.text = value;
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
        }

        private static void Close()
        {
            if (_screen == null) return;
            UnityEngine.Object.Destroy(_screen.gameObject);
            _screen = null;
        }

        internal static void Shutdown() => Close();
    }
}
