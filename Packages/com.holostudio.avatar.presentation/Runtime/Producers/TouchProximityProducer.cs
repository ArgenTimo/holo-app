using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>
    /// Produces <c>touch_proximity</c>: a screen touch (or mouse click on desktop) near the avatar's silhouette glitches
    /// the spot it landed on. Proximity is measured against the body capsules, not the mesh.
    /// </summary>
    public sealed class TouchProximityProducer : MonoBehaviour
    {
        [SerializeField] private HologramPresenter presenter;
        [SerializeField] private Camera viewCamera;

        private readonly List<WorldCapsule> _capsules = new List<WorldCapsule>();

        public void Configure(HologramPresenter targetPresenter, Camera targetCamera)
        {
            presenter = targetPresenter;
            viewCamera = targetCamera;
        }

        private void Update()
        {
            if (viewCamera == null || !TryGetPress(out var screenPoint)) return;
            Report(viewCamera.ScreenPointToRay(screenPoint));
        }

        /// <summary>Tests a ray against the avatar. Returns true and reports a pulse when it passes close enough.</summary>
        public bool Report(Ray ray)
        {
            var avatar = presenter != null ? presenter.Avatar : null;
            if (avatar == null || (avatar.Activity & AvatarActivity.Rebuilding) != 0) return false;

            CapsuleMath.ToWorld(avatar.Outputs.Colliders, _capsules);
            var rootScale = avatar.Root.lossyScale;
            var margin = presenter.Config.touchMargin * Mathf.Max(Mathf.Abs(rootScale.x), Mathf.Max(Mathf.Abs(rootScale.y), Mathf.Abs(rootScale.z)));

            var bestExcess = float.PositiveInfinity;
            var bestPoint = Vector3.zero;
            foreach (var capsule in _capsules)
            {
                var distance = CapsuleMath.RayToSegment(ray, capsule.Start, capsule.End, out var onRay, out var onAxis);
                var excess = distance - capsule.Radius;
                if (excess >= bestExcess) continue;

                bestExcess = excess;
                var outward = onRay - onAxis;
                bestPoint = outward.sqrMagnitude > 1e-10f
                    ? onAxis + outward.normalized * Mathf.Min(capsule.Radius, distance)
                    : onAxis;
            }

            if (bestExcess > margin) return false;

            var strength = bestExcess <= 0f ? 1f : 1f - Mathf.Clamp01(bestExcess / Mathf.Max(margin, 1e-5f));
            presenter.ReportTouch(bestPoint, strength);
            return true;
        }

        private static bool TryGetPress(out Vector2 screenPoint)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                screenPoint = Input.GetTouch(0).position;
                return true;
            }

            if (Input.GetMouseButtonDown(0))
            {
                screenPoint = Input.mousePosition;
                return true;
            }
#endif
            screenPoint = default;
            return false;
        }
    }
}
