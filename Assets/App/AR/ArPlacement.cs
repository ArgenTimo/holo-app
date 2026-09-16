using System;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.App.AR
{
    public enum PlacementResult
    {
        Placed = 0,

        /// <summary>Nothing to place, or the avatar is still building.</summary>
        NoAvatar = 1,

        /// <summary>Only a floor plane carries a standing character (05 §5.2).</summary>
        NotAFloor = 2,

        /// <summary>Tracking is lost: the avatar freezes where it is rather than drifting (05 §5.3).</summary>
        TrackingLost = 3,
    }

    /// <summary>
    /// Places an avatar on a detected floor plane and keeps its scale, rotation and position under control.
    ///
    /// Two rules from 05 §5.2 are enforced here because they are most of the perceived quality: the avatar is anchored
    /// to the plane's surface rather than to the ray hit point, so it never floats, and its size is expressed as a real
    /// height in metres from figurine to life size, snapping softly to both ends.
    /// </summary>
    public sealed class ArPlacement
    {
        /// <summary>Figurine size (05 §5.3).</summary>
        public const float MinHeightM = 0.15f;

        /// <summary>Life size (05 §5.3).</summary>
        public const float MaxHeightM = 1.7f;

        /// <summary>Within this distance of an end of the range, the size snaps to it.</summary>
        public const float SnapToleranceM = 0.06f;

        private IAvatarInstance _avatar;
        private float _naturalHeightM = 1f;

        public bool IsPlaced { get; private set; }

        public ArPlane Plane { get; private set; }

        /// <summary>Current height in metres; the user-facing size control.</summary>
        public float HeightM { get; private set; } = MaxHeightM;

        public float YawDegrees { get; private set; }

        /// <summary>False while tracking is lost: the placement is frozen and ignores input until it returns.</summary>
        public bool Tracking { get; private set; } = true;

        /// <summary>
        /// Places the avatar at a point on a floor plane. The hit point decides where along the floor, the plane decides
        /// the height of the floor itself.
        /// </summary>
        public PlacementResult Place(IAvatarInstance avatar, ArPlane plane, Vector3 hitPoint)
        {
            if (avatar == null || avatar.Root == null) return PlacementResult.NoAvatar;
            if ((avatar.Activity & AvatarActivity.Rebuilding) != 0) return PlacementResult.NoAvatar;
            if (plane.Kind != ArPlaneKind.Floor) return PlacementResult.NotAFloor;
            if (!Tracking) return PlacementResult.TrackingLost;

            _avatar = avatar;
            _naturalHeightM = Mathf.Max(0.05f, avatar.Outputs.Dimensions.TotalHeightM);
            Plane = plane;
            HeightM = Clamp(_naturalHeightM);
            IsPlaced = true;
            Apply(hitPoint);
            return PlacementResult.Placed;
        }

        /// <summary>Drag to reposition. Ignored while tracking is lost.</summary>
        public PlacementResult MoveTo(Vector3 hitPoint)
        {
            if (!IsPlaced || _avatar == null) return PlacementResult.NoAvatar;
            if (!Tracking) return PlacementResult.TrackingLost;
            Apply(hitPoint);
            return PlacementResult.Placed;
        }

        /// <summary>Two-finger rotate, in degrees around the vertical axis.</summary>
        public PlacementResult Rotate(float deltaDegrees)
        {
            if (!IsPlaced || _avatar == null) return PlacementResult.NoAvatar;
            if (!Tracking) return PlacementResult.TrackingLost;
            YawDegrees = Mathf.Repeat(YawDegrees + deltaDegrees, 360f);
            Apply(CurrentGroundPoint());
            return PlacementResult.Placed;
        }

        /// <summary>Pinch to scale, as a height in metres. Clamped to the range and snapped softly to its ends.</summary>
        public PlacementResult SetHeight(float metres)
        {
            if (!IsPlaced || _avatar == null) return PlacementResult.NoAvatar;
            if (!Tracking) return PlacementResult.TrackingLost;
            HeightM = Clamp(metres);
            Apply(CurrentGroundPoint());
            return PlacementResult.Placed;
        }

        /// <summary>
        /// Follows the session state. Losing tracking freezes the avatar; regaining it resumes control without moving
        /// anything, so the avatar never jumps to a stale pose.
        /// </summary>
        public void SetTracking(bool tracking) => Tracking = tracking;

        /// <summary>
        /// The device revised a plane. When it is the one the avatar stands on, the avatar follows the corrected
        /// surface instead of hanging above or sinking into it — a plane settling by a few centimetres is ordinary, and
        /// treating the first report as final is what makes a figure float. Any other plane changes nothing here.
        /// Frozen while tracking is lost, like every other movement (05 §5.3).
        /// </summary>
        public PlacementResult OnPlaneUpdated(ArPlane plane)
        {
            if (!IsPlaced || _avatar == null) return PlacementResult.NoAvatar;
            if (!plane.Equals(Plane)) return PlacementResult.Placed;
            if (!Tracking) return PlacementResult.TrackingLost;

            Plane = plane;
            Apply(CurrentGroundPoint());
            return PlacementResult.Placed;
        }

        /// <summary>Forgets the placement, for a character switch or a new session.</summary>
        public void Clear()
        {
            IsPlaced = false;
            _avatar = null;
        }

        private static float Clamp(float metres)
        {
            var clamped = Mathf.Clamp(metres, MinHeightM, MaxHeightM);
            if (clamped - MinHeightM < SnapToleranceM) return MinHeightM;
            if (MaxHeightM - clamped < SnapToleranceM) return MaxHeightM;
            return clamped;
        }

        private Vector3 CurrentGroundPoint() => _avatar.Root.position;

        private void Apply(Vector3 hitPoint)
        {
            // Anchored to the plane's surface, never to the hit point's own height.
            var position = new Vector3(hitPoint.x, Plane.Centre.y, hitPoint.z);
            var scale = HeightM / _naturalHeightM;
            _avatar.Root.SetPositionAndRotation(position, Quaternion.Euler(0f, YawDegrees, 0f));
            _avatar.Root.localScale = Vector3.one * scale;
        }
    }
}
