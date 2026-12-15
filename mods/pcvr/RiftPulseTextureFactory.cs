using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HMUI;

namespace RiftPulse.Pcvr
{
    /// <summary>
    /// Single rendering path for every PCVR RiftPulse surface.
    /// Never reads or assigns Beat Saber's skin-specific NoGlow material.
    /// All Images use Unity's texture-sampling UI/Default shader.
    /// </summary>
    public static class RiftPulseTextureFactory
    {
        private static readonly Dictionary<uint, Sprite> SolidSprites = new Dictionary<uint, Sprite>();
        private static Material? _uiMaterial;
        private static bool _reportedMissingShader;
        private static Sprite? _mainMenuBackgroundSprite;

        public static Material? GetUiMaterial()
        {
            if (_uiMaterial != null) return _uiMaterial;

            var shader = Shader.Find("UI/Default");
            if (shader == null)
            {
                if (!_reportedMissingShader)
                {
                    Debug.LogError("[RiftPulse] Unity UI/Default shader is unavailable. No skin-specific fallback will be used.");
                    _reportedMissingShader = true;
                }
                return null;
            }

            _uiMaterial = new Material(shader)
            {
                name = "RiftPulse UI  /  UI-Default",
                hideFlags = HideFlags.HideAndDontSave
            };
            if (_uiMaterial.HasProperty("_Color"))
                _uiMaterial.SetColor("_Color", Color.white);
            Debug.Log("[RiftPulse] All PCVR images use the same UI/Default material.");
            return _uiMaterial;
        }

        public static Sprite GetSolidColorSprite(Color color)
        {
            var pixel = (Color32)color;
            var key = ((uint)pixel.r << 24) | ((uint)pixel.g << 16) | ((uint)pixel.b << 8) | pixel.a;
            if (SolidSprites.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false)
            {
                name = "RiftPulse RGBA " + pixel.r + "-" + pixel.g + "-" + pixel.b + "-" + pixel.a,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[16];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = pixel;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            var sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f),
                new Vector2(0.5f, 0.5f), 100f);
            sprite.name = "RiftPulse RGBA Sprite " + pixel.r + "-" + pixel.g + "-" + pixel.b + "-" + pixel.a;
            SolidSprites[key] = sprite;
            return sprite;
        }

        public static Sprite GetMainMenuBackgroundSprite()
        {
            if (_mainMenuBackgroundSprite != null) return _mainMenuBackgroundSprite;

            const int width = 768;
            const int height = 512;
            var pixels = new Color32[width * height];

            for (var y = 0; y < height; y++)
            {
                var vertical = Mathf.Abs((y / (float)(height - 1)) - 0.5f) * 2f;
                for (var x = 0; x < width; x++)
                {
                    var horizontal = Mathf.Abs((x / (float)(width - 1)) - 0.5f) * 2f;
                    var edge = Mathf.Clamp01(Mathf.Max(horizontal, vertical));
                    pixels[y * width + x] = new Color32(
                        (byte)(3 + edge * 2f),
                        (byte)(7 + edge * 4f),
                        (byte)(16 + edge * 10f),
                        255);
                }
            }

            var trace = new Color32(6, 43, 68, 255);
            var brightTrace = new Color32(8, 72, 105, 255);
            DrawLine(pixels, width, height, 0, 44, 90, 44, trace, 2);
            DrawLine(pixels, width, height, 90, 44, 135, 0, trace, 2);
            DrawLine(pixels, width, height, width - 1, 44, width - 91, 44, trace, 2);
            DrawLine(pixels, width, height, width - 91, 44, width - 136, 0, trace, 2);
            DrawLine(pixels, width, height, 0, height - 45, 90, height - 45, trace, 2);
            DrawLine(pixels, width, height, width - 1, height - 45, width - 91, height - 45, trace, 2);

            var pulseY = new[] { 160, 160, 160, 149, 173, 152, 160, 160, 160 };
            var pulseX = new[] { 0, 12, 25, 31, 37, 44, 52, 58, 70 };
            for (var i = 0; i < pulseX.Length - 1; i++)
            {
                DrawLine(pixels, width, height, pulseX[i], pulseY[i],
                    pulseX[i + 1], pulseY[i + 1], brightTrace, 2);
                DrawLine(pixels, width, height, width - 1 - pulseX[i], pulseY[i],
                    width - 1 - pulseX[i + 1], pulseY[i + 1], brightTrace, 2);
            }

            for (var i = 0; i < 80; i++)
            {
                var x = (i * 137 + 41) % width;
                var y = (i * 89 + 19) % height;
                if (x > 130 && x < width - 130 && y > 120 && y < height - 120) continue;
                pixels[y * width + x] = (i % 5 == 0) ? brightTrace : new Color32(7, 28, 48, 255);
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "RiftPulse Main Menu Circuit Texture",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            _mainMenuBackgroundSprite = Sprite.Create(texture,
                new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
            _mainMenuBackgroundSprite.name = "RiftPulse Main Menu Circuit Sprite";
            return _mainMenuBackgroundSprite;
        }

        private static void DrawLine(Color32[] pixels, int width, int height,
            int x0, int y0, int x1, int y1, Color32 color, int thickness)
        {
            var dx = Math.Abs(x1 - x0);
            var sx = x0 < x1 ? 1 : -1;
            var dy = -Math.Abs(y1 - y0);
            var sy = y0 < y1 ? 1 : -1;
            var error = dx + dy;
            while (true)
            {
                for (var oy = -thickness / 2; oy <= thickness / 2; oy++)
                {
                    for (var ox = -thickness / 2; ox <= thickness / 2; ox++)
                    {
                        var px = x0 + ox;
                        var py = y0 + oy;
                        if (px >= 0 && px < width && py >= 0 && py < height)
                            pixels[py * width + px] = color;
                    }
                }
                if (x0 == x1 && y0 == y1) break;
                var twice = 2 * error;
                if (twice >= dy) { error += dy; x0 += sx; }
                if (twice <= dx) { error += dx; y0 += sy; }
            }
        }

        /// <summary>
        /// Sets the same material and vertex tint on native HMUI and plain Unity
        /// Images. Existing rounded sprites and sliced geometry are preserved.
        /// </summary>
        public static void ApplyTintedColor(Image? image, Color color, bool raycastTarget = false)
        {
            if (image == null) return;
            var material = GetUiMaterial();
            if (material == null) return;

            image.enabled = true;
            image.material = material;
            image.color = color;
            image.raycastTarget = raycastTarget;
            if (image is ImageViewBase imageView)
            {
                // HMUI ImageViewBase renders its vertex tint from color0/color1.
                // White here overrides Graphic.color and turns tinted panels white.
                imageView.gradient = false;
                imageView.color0 = color;
                imageView.color1 = color;
            }
            image.SetAllDirty();
        }

        public static void ApplyUiMaterial(Image? image)
        {
            if (image == null) return;
            var material = GetUiMaterial();
            if (material == null) return;
            // Material assignment must not rewrite HMUI's authored vertex
            // colors or gradient. Tinting is handled only by ApplyTintedColor.
            image.material = material;
            image.SetAllDirty();
        }

        public static void ApplyUiMaterialToSubtree(Transform? root)
        {
            if (root == null) return;
            foreach (var image in root.GetComponentsInChildren<Image>(true))
                ApplyUiMaterial(image);
        }

        public static void ApplyPanelBackgrounds(Transform panel, Color color)
        {
            if (panel == null) return;
            ApplyUiMaterialToSubtree(panel);
            var count = 0;
            foreach (var image in panel.GetComponentsInChildren<Image>(true))
            {
                if (image == null || image.GetComponentInParent<Button>() != null)
                    continue;
                if (string.Equals(image.gameObject.name, "RiftPulse Main Menu Texture", StringComparison.Ordinal))
                    continue;

                var name = image.gameObject.name;
                var isPanelSurface = image is ImageViewBase ||
                    image.transform == panel ||
                    name.IndexOf("background", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("surface", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("panel", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isPanelSurface) continue;

                ApplyTintedColor(image, color, false);
                count++;
            }

            if (count == 0)
                Debug.LogWarning("[RiftPulse] No panel surface was found under " + panel.name + ".");
            else
                Debug.Log("[RiftPulse] Recolored " + count + " PCVR panel surface(s) with the RiftPulse UI shader.");
        }

        /// <summary>
        /// Bakes colors into the sprite for RiftPulse-owned Images. Native HMUI
        /// ImageViewBase components retain their shape and receive the same
        /// UI/Default material through ApplyTintedColor.
        /// </summary>
        public static void ApplySolidColor(Image? image, Color color, bool raycastTarget = false)
        {
            if (image == null) return;
            if (image is ImageViewBase)
            {
                ApplyTintedColor(image, color, raycastTarget);
                return;
            }

            var material = GetUiMaterial();
            if (material == null) return;
            image.enabled = true;
            image.sprite = GetSolidColorSprite(color);
            image.type = Image.Type.Simple;
            image.color = Color.white;
            image.material = material;
            image.raycastTarget = raycastTarget;
            image.preserveAspect = false;
            image.SetAllDirty();
        }
    }
}