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