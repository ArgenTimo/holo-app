using Holostudio.Avatar.Core;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.App.AR.Tests
{
    // 05 §5.2 anchor to the plane and not the hit point; §5.3 scale range, soft snapping, freeze on tracking loss.
    public sealed class ArPlacementTests
    {
        private PlaceableAvatar _avatar;
        private ArPlacement _placement;
        private ArPlane _floor;

        [SetUp]
        public void SetUp()
        {
            _avatar = new PlaceableAvatar(heightM: 1.75f);
            _placement = new ArPlacement();
            _floor = new ArPlane("floor", ArPlaneKind.Floor, new Vector3(0f, 0.4f, 0f), Quaternion.identity, new Vector2(2f, 2f));
        }

        [TearDown]
        public void TearDown() => _avatar.Dispose();

        [Test]
        public void The_avatar_stands_on_the_plane_not_at_the_hit_point_height()
        {
            // A ray hit a few centimetres above the floor: the character still stands on the floor.
            var result = _placement.Place(_avatar, _floor, new Vector3(1.2f, 0.63f, -0.4f));

            Assert.AreEqual(PlacementResult.Placed, result);
            Assert.AreEqual(new Vector3(1.2f, 0.4f, -0.4f), _avatar.Root.position);
        }

        [Test]
        public void Only_a_floor_carries_a_standing_character()
        {
            var table = new ArPlane("t", ArPlaneKind.Table, Vector3.zero, Quaternion.identity, Vector2.one);

            Assert.AreEqual(PlacementResult.NotAFloor, _placement.Place(_avatar, table, Vector3.zero));
            Assert.IsFalse(_placement.IsPlaced);
        }

        [Test]
        public void An_avatar_still_building_is_not_placed()
        {
            _avatar.Activity = AvatarActivity.Rebuilding;

            Assert.AreEqual(PlacementResult.NoAvatar, _placement.Place(_avatar, _floor, Vector3.zero));
        }

        [Test]
        public void Size_is_a_height_in_metres_within_the_documented_range()
        {
            _placement.Place(_avatar, _floor, Vector3.zero);

            _placement.SetHeight(1.0f);
            Assert.AreEqual(1.0f, _placement.HeightM, 1e-4f);
            Assert.AreEqual(1.0f / 1.75f, _avatar.Root.localScale.y, 1e-4f, "scale follows the avatar's real height");

            _placement.SetHeight(5f);
            Assert.AreEqual(ArPlacement.MaxHeightM, _placement.HeightM, "clamped to life size");

            _placement.SetHeight(0.01f);
            Assert.AreEqual(ArPlacement.MinHeightM, _placement.HeightM, "clamped to figurine size");
        }

        [Test]
        public void Size_snaps_softly_to_both_ends()
        {
            _placement.Place(_avatar, _floor, Vector3.zero);

            _placement.SetHeight(ArPlacement.MinHeightM + ArPlacement.SnapToleranceM * 0.5f);
            Assert.AreEqual(ArPlacement.MinHeightM, _placement.HeightM);

            _placement.SetHeight(ArPlacement.MaxHeightM - ArPlacement.SnapToleranceM * 0.5f);
            Assert.AreEqual(ArPlacement.MaxHeightM, _placement.HeightM);

            _placement.SetHeight(0.9f);
            Assert.AreEqual(0.9f, _placement.HeightM, 1e-4f, "the middle of the range does not snap");
        }

        [Test]
        public void Rotation_turns_around_the_vertical_axis_and_wraps()
        {
            _placement.Place(_avatar, _floor, Vector3.zero);

            _placement.Rotate(90f);
            Assert.AreEqual(90f, _placement.YawDegrees, 1e-4f);
            Assert.AreEqual(90f, _avatar.Root.rotation.eulerAngles.y, 1e-3f);

            _placement.Rotate(300f);
            Assert.AreEqual(30f, _placement.YawDegrees, 1e-3f);
        }

        [Test]
        public void Moving_keeps_the_avatar_on_the_floor()
        {
            _placement.Place(_avatar, _floor, Vector3.zero);

            _placement.MoveTo(new Vector3(-0.7f, 2f, 0.9f));

            Assert.AreEqual(new Vector3(-0.7f, 0.4f, 0.9f), _avatar.Root.position);
        }

        [Test]
        public void Tracking_loss_freezes_the_avatar_instead_of_letting_it_drift()
        {
            _placement.Place(_avatar, _floor, new Vector3(1f, 0f, 1f));
            var frozen = _avatar.Root.position;
            var frozenScale = _avatar.Root.localScale;

            _placement.SetTracking(false);

            Assert.AreEqual(PlacementResult.TrackingLost, _placement.MoveTo(new Vector3(5f, 0f, 5f)));
            Assert.AreEqual(PlacementResult.TrackingLost, _placement.Rotate(45f));
            Assert.AreEqual(PlacementResult.TrackingLost, _placement.SetHeight(0.2f));
            Assert.AreEqual(frozen, _avatar.Root.position);
            Assert.AreEqual(frozenScale, _avatar.Root.localScale);

            _placement.SetTracking(true);
            Assert.AreEqual(PlacementResult.Placed, _placement.MoveTo(new Vector3(2f, 0f, 2f)));
            Assert.AreEqual(new Vector3(2f, 0.4f, 2f), _avatar.Root.position, "control returns without a jump");
        }

        [Test]
        public void Placing_while_tracking_is_lost_is_refused()
        {
            _placement.SetTracking(false);

            Assert.AreEqual(PlacementResult.TrackingLost, _placement.Place(_avatar, _floor, Vector3.zero));
        }

        [Test]
        public void Nothing_can_be_moved_before_it_is_placed()
        {
            Assert.AreEqual(PlacementResult.NoAvatar, _placement.MoveTo(Vector3.zero));
            Assert.AreEqual(PlacementResult.NoAvatar, _placement.Rotate(10f));
            Assert.AreEqual(PlacementResult.NoAvatar, _placement.SetHeight(1f));
        }

        [Test]
        public void The_avatar_follows_the_floor_when_the_device_settles_it()
        {
            _placement.Place(_avatar, _floor, new Vector3(1.2f, 0.5f, -0.4f));

            // The same plane, two centimetres lower: ordinary on a device, and taking the first report as final is
            // exactly what leaves a figure hanging in the air.
            var settled = new ArPlane("floor", ArPlaneKind.Floor, new Vector3(0f, 0.38f, 0f), Quaternion.identity, new Vector2(4f, 4f));

            Assert.AreEqual(PlacementResult.Placed, _placement.OnPlaneUpdated(settled));
            Assert.AreEqual(new Vector3(1.2f, 0.38f, -0.4f), _avatar.Root.position, "follows the floor without sliding sideways");
            Assert.AreEqual(0.38f, _placement.Plane.Centre.y, 1e-4f);
        }

        [Test]
        public void A_revision_of_another_plane_moves_nothing()
        {
            _placement.Place(_avatar, _floor, new Vector3(1f, 0f, 1f));
            var standing = _avatar.Root.position;

            var elsewhere = new ArPlane("other_floor", ArPlaneKind.Floor, new Vector3(0f, 3f, 0f), Quaternion.identity, Vector2.one);

            Assert.AreEqual(PlacementResult.Placed, _placement.OnPlaneUpdated(elsewhere));
            Assert.AreEqual(standing, _avatar.Root.position);
            Assert.AreEqual(0.4f, _placement.Plane.Centre.y, 1e-4f, "still standing on its own plane");
        }

        [Test]
        public void A_revision_while_tracking_is_lost_is_refused_like_every_other_movement()
        {
            _placement.Place(_avatar, _floor, new Vector3(1f, 0f, 1f));
            var frozen = _avatar.Root.position;
            _placement.SetTracking(false);

            var settled = new ArPlane("floor", ArPlaneKind.Floor, new Vector3(0f, 0.1f, 0f), Quaternion.identity, Vector2.one);

            Assert.AreEqual(PlacementResult.TrackingLost, _placement.OnPlaneUpdated(settled));
            Assert.AreEqual(frozen, _avatar.Root.position);
        }
    }
}
