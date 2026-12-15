using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HMUI;

namespace RiftPulse.Pcvr
{
    /// <summary>
    /// Single rendering path for every PCVR RiftPulse surface.
    /// Uses Beat Saber's native UINoGlow material for game-compatible UI rendering.
    /// RiftPulse-created Images use the loaded game-owned UINoGlow material.
    /// </summary>
    public static class RiftPulseTextureFactory
    {
        private static readonly Dictionary<uint, Sprite> SolidSprites = new Dictionary<uint, Sprite>();
        private static Material? _uiMaterial;
        private static bool _reportedMissingNoGlow;
        private static int _lastNoGlowLookupFrame = -1;
        private static Sprite? _mainMenuBackgroundSprite;

        /// <summary>
        /// Beat Saber renders menu Images with its own UINoGlow material.
        /// A freshly-created UI/Default material is not equivalent in the
        /// game's UI pipeline and can produce an opaque white surface.
        /// Resolve the exact game-owned material once it has been loaded.
        /// </summary>
        public static Material? GetUiMaterial()
        {
            if (_uiMaterial != null) return _uiMaterial;

            // Retry next frame if the menu material is not loaded yet, but
            // avoid scanning every material for every Image in one frame.
            if (_lastNoGlowLookupFrame == Time.frameCount) return null;
            _lastNoGlowLookupFrame = Time.frameCount;

            foreach (var candidate in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (candidate == null ||
                    !string.Equals(candidate.name, "UINoGlow", StringComparison.Ordinal))
                    continue;

                _uiMaterial = candidate;
                Debug.Log("[RiftPulse] Using Beat Saber built-in UINoGlow UI material.");
                return _uiMaterial;
            }

            if (!_reportedMissingNoGlow)
            {
                Debug.LogWarning("[RiftPulse] Beat Saber UINoGlow is not loaded yet; custom surfaces will be left untouched until it becomes available.");
                _reportedMissingNoGlow = true;
            }
            return null;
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