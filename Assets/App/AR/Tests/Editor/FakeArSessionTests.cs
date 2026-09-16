using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.App.AR.Tests
{
    // 05 §5.5 occlusion as a declared capability; §5.6 device tiers; §5.3 tracking loss; §5.4 lighting may be absent.
    public sealed class FakeArSessionTests
    {
        private static FakeArSession Session(ArDeviceProfile profile) => new FakeArSession(new DeclaredProfileSource(profile));

        [Test]
        public void An_unsupported_device_says_so_and_does_not_pretend_to_work()
        {
            var session = Session(ArDeviceProfile.Unsupported);
            var states = new List<ArSessionState>();
            session.StateChanged += states.Add;

            session.Start();

            Assert.AreEqual(ArSessionState.Unsupported, session.State);
            CollectionAssert.AreEqual(new[] { ArSessionState.Unsupported }, states);
            Assert.IsEmpty(session.Planes);
        }

        [Test]
        public void A_session_searches_until_a_plane_is_found()
        {
            var session = Session(ArDeviceProfile.Mid);
            session.Start();
            Assert.AreEqual(ArSessionState.Searching, session.State, "no plane yet: still searching, not tracking");

            ArPlane? found = null;
            session.PlaneFound += p => found = p;
            var plane = session.DiscoverPlane(ArPlaneKind.Floor, y: 0.1f);

            Assert.AreEqual(ArSessionState.Tracking, session.State);
            Assert.AreEqual(plane, found);
            Assert.AreEqual(1, session.Planes.Count);
        }

        [Test]
        public void A_plane_is_never_found_if_the_device_never_finds_one()
        {
            var session = Session(ArDeviceProfile.Mid);
            session.Start();

            Assert.AreEqual(ArSessionState.Searching, session.State);
            Assert.IsEmpty(session.Planes, "the failure of finding nothing is reachable, not just the happy path");
        }

        [Test]
        public void Tracking_is_lost_and_recovered()
        {
            var session = Session(ArDeviceProfile.Mid);
            session.Start();
            session.DiscoverPlane();
            var states = new List<ArSessionState>();
            session.StateChanged += states.Add;

            session.LoseTracking();
            session.RecoverTracking();

            CollectionAssert.AreEqual(new[] { ArSessionState.TrackingLost, ArSessionState.Tracking }, states);
        }

        [Test]
        public void Recovering_without_a_plane_goes_back_to_searching()
        {
            var session = Session(ArDeviceProfile.Mid);
            session.Start();
            session.LoseTracking();

            session.RecoverTracking();

            Assert.AreEqual(ArSessionState.Searching, session.State);
        }

        [Test]
        public void Occlusion_is_refused_where_the_device_does_not_declare_it()
        {
            var low = Session(ArDeviceProfile.Low);
            low.Start();
            Assert.IsFalse(low.TryEnableOcclusion(), "a low tier does not get occlusion by accident");
            Assert.IsFalse(low.OcclusionEnabled);

            var mid = Session(ArDeviceProfile.Mid);
            mid.Start();
            Assert.IsTrue(mid.TryEnableOcclusion());
            Assert.IsTrue(mid.OcclusionEnabled);
        }

        [Test]
        public void Person_occlusion_and_body_tracking_are_declared_per_device()
        {
            Assert.IsFalse(ArDeviceProfile.Mid.PersonOcclusion, "most Android devices: absent, and stated as such");
            Assert.IsFalse(ArDeviceProfile.Mid.BodyTracking);
            Assert.IsTrue(ArDeviceProfile.High.PersonOcclusion);
            Assert.IsTrue(ArDeviceProfile.High.BodyTracking);
            Assert.AreEqual(200, ArDeviceProfile.Mid.ParticleBudget);
            Assert.AreEqual(400, ArDeviceProfile.High.ParticleBudget);
        }

        [Test]
        public void Lighting_may_simply_be_unavailable()
        {
            var session = Session(ArDeviceProfile.Low);
            session.Start();

            Assert.IsNull(session.Light, "no estimate: the caller falls back to a neutral setup rather than inventing one");

            session.SetLight(new ArLightEstimate(Vector3.down, 800f, Color.white));
            Assert.IsNotNull(session.Light);
            Assert.AreEqual(800f, session.Light.Value.IntensityLumens);
        }

        [Test]
        public void A_failed_session_stays_failed_until_restarted()
        {
            var session = Session(ArDeviceProfile.High);
            session.Start();
            session.DiscoverPlane();

            session.Fail();
            Assert.AreEqual(ArSessionState.Failed, session.State);

            session.RecoverTracking();
            Assert.AreEqual(ArSessionState.Failed, session.State, "recovery does not resurrect a failed session");

            session.Start();
            Assert.AreEqual(ArSessionState.Tracking, session.State);
        }

        [Test]
        public void Stopping_releases_occlusion_and_returns_to_idle()
        {
            var session = Session(ArDeviceProfile.High);
            session.Start();
            session.TryEnableOcclusion();

            session.Stop();

            Assert.AreEqual(ArSessionState.Idle, session.State);
            Assert.IsFalse(session.OcclusionEnabled);
        }

        [Test]
        public void A_plane_may_arrive_after_a_long_wait()
        {
            // A slow room is not a broken session: it keeps searching, and how long it has been searching is readable,
            // because 05 §5.3 requires a hint while the user waits and measures launch to first placement.
            var now = new DateTimeOffset(2026, 9, 16, 9, 0, 0, TimeSpan.Zero);
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid), () => now);

            session.Start();
            now = now.AddSeconds(50);

            Assert.AreEqual(ArSessionState.Searching, session.State, "still looking, not failed");
            Assert.AreEqual(50d, session.SearchingFor.TotalSeconds, 1e-6);

            session.DiscoverPlane();

            Assert.AreEqual(ArSessionState.Tracking, session.State);
            Assert.AreEqual(TimeSpan.Zero, session.SearchingFor, "the wait ends when the plane arrives");
        }

        [Test]
        public void A_plane_the_device_revises_is_reported_and_replaces_the_old_one()
        {
            var session = Session(ArDeviceProfile.Mid);
            session.Start();
            var plane = session.DiscoverPlane(ArPlaneKind.Floor, y: 0.4f);
            var updates = new List<ArPlane>();
            session.PlaneUpdated += updates.Add;

            // The same plane, settled two centimetres lower and grown wider: what a device does while the room is explored.
            var settled = new ArPlane(plane.Id, ArPlaneKind.Floor, new Vector3(0f, 0.38f, 0f), Quaternion.identity, new Vector2(4f, 4f));
            session.UpdatePlane(settled);

            Assert.AreEqual(1, updates.Count);
            Assert.AreEqual(0.38f, updates[0].Centre.y, 1e-4f);
            Assert.AreEqual(1, session.Planes.Count, "a revision is not a second plane");
            Assert.AreEqual(0.38f, session.Planes[0].Centre.y, 1e-4f);
        }

        [Test]
        public void Revising_a_plane_nobody_discovered_is_refused()
        {
            var session = Session(ArDeviceProfile.Mid);
            session.Start();

            var stranger = new ArPlane("never_seen", ArPlaneKind.Floor, Vector3.zero, Quaternion.identity, Vector2.one);

            Assert.Throws<InvalidOperationException>(() => session.UpdatePlane(stranger),
                "a fake that invents device behaviour lets a test pass against something that cannot happen");
        }
    }
}
