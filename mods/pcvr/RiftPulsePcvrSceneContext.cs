using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiftPulse.Pcvr
{
    internal static class RiftPulsePcvrSceneContext
    {
        internal static bool CurrentIsGameplayScene
        {
            get
            {
                try
                {
                    var name = SceneManager.GetActiveScene().name ?? string.Empty;
                    return name.IndexOf("GameCore", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Gameplay", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                catch { return false; }
            }
        }

        internal static Vector3 AnchorPosition(Transform cameraTransform)
        {
            if (cameraTransform == null) return Vector3.zero;
            var root = cameraTransform.root;
            var anchor = root != null ? root.position : cameraTransform.position;
            var trackedHeadHeight = cameraTransform.position.y - anchor.y;
            if (trackedHeadHeight < 0.75f || trackedHeadHeight > 2.35f)
            {
                var localHeadHeight = cameraTransform.localPosition.y;
                if (localHeadHeight < 0.75f || localHeadHeight > 2.35f)
                    localHeadHeight = 1.6f;
                anchor.y = cameraTransform.position.y - localHeadHeight;
            }
            return anchor;
        }

        internal static Vector3 HorizontalForward(Transform cameraTransform)
        {
            var origin = cameraTransform != null && cameraTransform.root != null
                ? cameraTransform.root : cameraTransform;
            var forward = origin != null ? origin.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f && cameraTransform != null)
            {
                forward = cameraTransform.forward;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            return forward.normalized;
        }

        internal static Vector3 HorizontalRight(Transform cameraTransform) =>
            Vector3.Cross(Vector3.up, HorizontalForward(cameraTransform)).normalized;

        internal static Quaternion HorizontalCameraRotation(Transform cameraTransform) =>
            Quaternion.LookRotation(HorizontalForward(cameraTransform), Vector3.up);
    }
}