using System.Collections.Generic;
using System.Linq;
using Holostudio.Avatar.Core;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.Avatar.Presentation.Tests
{
    // T-PRE-4 (10 §10.4): a particle crossing each region triggers a localised glitch on that region.
    //   1. the detector reports the region of the capsule actually crossed;
    //   2. the spatial mask point lies within that capsule;
    //   3. the mask at the hit point exceeds the mask at a point in a different region.
    public sealed class SpatialLocalisationTests
    {
        private TestAvatar _avatar;
        private PresentationConfig _config;
        private GameObject _presenterObject;
        private HologramPresenter _presenter;

        [SetUp]
        public void SetUp()
        {
            _avatar = new TestAvatar();
            _config = ScriptableObject.CreateInstance<PresentationConfig>();
            _config.idleFlickerLevel = 0f;
            _config.dropout.ratePerSecond = 0f;
            _presenterObject = new GameObject("Presenter");
            _presenter = _presenterObject.AddComponent<HologramPresenter>();
            _presenter.Initialise(_config);
            _presenter.Bind(_avatar);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_presenterObject);
            _avatar.Dispose();
            Object.DestroyImmediate(_config);
        }

        private static Vector3 Midpoint(BodyCapsule capsule) =>
            capsule.Bone.TransformPoint((capsule.LocalStart + capsule.LocalEnd) * 0.5f);

        private BodyCapsule FirstIn(BodyRegion region) => _avatar.Outputs.Colliders.First(c => c.Region == region);

        [TestCase(BodyRegion.Head, BodyRegion.Legs)]
        [TestCase(BodyRegion.Torso, BodyRegion.Head)]
        [TestCase(BodyRegion.Arms, BodyRegion.Legs)]
        [TestCase(BodyRegion.Legs, BodyRegion.Head)]
        public void Particle_crossing_a_region_glitches_that_region(BodyRegion crossed, BodyRegion elsewhere)
        {
            var target = FirstIn(crossed);
            var hitPoint = Midpoint(target);
            var detector = new ParticleIntersectionDetector();
            var hits = new List<ParticleHit>();

            // A particle enters the capsule from outside the body: first in front of the avatar, then inside.
            // (Directly above a torso or leg capsule lies another capsule, which would already count as inside.)
            detector.Detect(_avatar.Outputs.Colliders, new[] { hitPoint + Vector3.back * 1f }, new uint[] { 42 }, 1, hits);
            Assert.IsEmpty(hits);
            detector.Detect(_avatar.Outputs.Colliders, new[] { hitPoint }, new uint[] { 42 }, 1, hits);

            // 1. the region reported is the one crossed
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(crossed, hits[0].Region);

            _presenter.ReportParticleHit(hits[0], 1f);
            _presenter.Step(_config.instantEnvelope.attack);
            var frame = _presenter.Mixer.Frame;

            // 2. the mask point lies within the crossed capsule (object space -> world)
            Assert.AreEqual(1, frame.PointCount);
            var maskPointWorld = _avatar.Root.TransformPoint(frame.Points[0]);
            var world = new List<WorldCapsule>();
            CapsuleMath.ToWorld(_avatar.Outputs.Colliders, world);
            var containing = CapsuleMath.FindContaining(maskPointWorld, world);
            Assert.GreaterOrEqual(containing, 0, "mask point is outside every capsule");
            Assert.AreEqual(crossed, world[containing].Region);

            // 3. the mask at the hit exceeds the mask in another region
            var atHit = SpatialMask.Evaluate(_avatar.Root.InverseTransformPoint(hitPoint), frame.Points, frame.Weights, frame.PointCount);
            var otherPoint = _avatar.Root.InverseTransformPoint(Midpoint(FirstIn(elsewhere)));
            var atOther = SpatialMask.Evaluate(otherPoint, frame.Points, frame.Weights, frame.PointCount);
            Assert.Greater(atHit, atOther);
            Assert.AreEqual(0f, atOther, "a glitch on one region must not reach a distant one");
        }

        [Test]
        public void A_particle_staying_inside_is_reported_once()
        {
            var point = Midpoint(FirstIn(BodyRegion.Torso));
            var detector = new ParticleIntersectionDetector();
            var hits = new List<ParticleHit>();
            var total = 0;

            for (var frame = 0; frame < 10; frame++)
            {
                detector.Detect(_avatar.Outputs.Colliders, new[] { point }, new uint[] { 7 }, 1, hits);
                total += hits.Count;
            }

            Assert.AreEqual(1, total);
        }

        [Test]
        public void Particles_outside_every_capsule_are_not_reported()
        {
            var detector = new ParticleIntersectionDetector();
            var hits = new List<ParticleHit>();
            var far = new[] { new Vector3(3f, 1f, 0f), new Vector3(0f, 3f, 0f), new Vector3(0f, 1f, -2f) };

            detector.Detect(_avatar.Outputs.Colliders, far, new uint[] { 1, 2, 3 }, 3, hits);

            Assert.IsEmpty(hits);
        }

        [Test]
        public void Capsules_follow_avatar_scale_and_movement()
        {
            _avatar.Root.position = new Vector3(5f, 0f, 2f);
            _avatar.Root.localScale = Vector3.one * 0.2f; // figurine scale
            var head = FirstIn(BodyRegion.Head);
            var detector = new ParticleIntersectionDetector();
            var hits = new List<ParticleHit>();

            detector.Detect(_avatar.Outputs.Colliders, new[] { Midpoint(head) }, new uint[] { 9 }, 1, hits);

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(BodyRegion.Head, hits[0].Region);
        }

        [Test]
        public void Touch_is_localised_where_the_ray_lands()
        {
            var cameraObject = new GameObject("Camera");
            try
            {
                var producer = cameraObject.AddComponent<TouchProximityProducer>();
                producer.Configure(_presenter, cameraObject.AddComponent<Camera>());
                var head = Midpoint(FirstIn(BodyRegion.Head));

                Assert.IsTrue(producer.Report(new Ray(head + Vector3.back * 2f, Vector3.forward)));
                _presenter.Step(_config.instantEnvelope.attack);
                var frame = _presenter.Mixer.Frame;

                var atHead = SpatialMask.Evaluate(_avatar.Root.InverseTransformPoint(head), frame.Points, frame.Weights, frame.PointCount);
                var atFeet = SpatialMask.Evaluate(_avatar.Root.InverseTransformPoint(Midpoint(FirstIn(BodyRegion.Legs))), frame.Points, frame.Weights, frame.PointCount);
                Assert.Greater(atHead, 0f);
                Assert.AreEqual(0f, atFeet);
                Assert.AreEqual(0f, frame.Global, "a touch must not glitch the whole body");
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void Touch_far_from_the_avatar_produces_nothing()
        {
            var cameraObject = new GameObject("Camera");
            try
            {
                var producer = cameraObject.AddComponent<TouchProximityProducer>();
                producer.Configure(_presenter, cameraObject.AddComponent<Camera>());

                Assert.IsFalse(producer.Report(new Ray(new Vector3(3f, 1f, -2f), Vector3.forward)));
                _presenter.Step(0.05f);
                Assert.AreEqual(0, _presenter.Mixer.Frame.PointCount);
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
