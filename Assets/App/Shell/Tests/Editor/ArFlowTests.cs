using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.AR;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;
using Holostudio.App.Engagement;
using Holostudio.Avatar.Core;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.App.Shell.Tests
{
    /// <summary>
    /// The whole path on the fake session: launch → plane search → placement → photo. If this cannot run without a
    /// device, the abstraction is not doing its job and the device's arrival would rewrite the shell (11 §11.1 S3).
    /// </summary>
    public sealed class ArFlowTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private sealed class FakeClock : IEngagementClock
        {
            public int Today { get; set; } = 740000;
            public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);
        }

        private sealed class FakeFrameRenderer : IFrameRenderer
        {
            public Texture2D Render(Camera camera, int width, int height, LayerMask hiddenLayers)
            {
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.SetPixels32(Enumerable.Repeat(new Color32(20, 20, 20, 255), width * height).ToArray());
                texture.Apply();
                return texture;
            }
        }

        /// <summary>A placeable avatar: a root and a height, which is all placement needs from the contract.</summary>
        private sealed class FlowAvatar : IAvatarInstance
        {
            private readonly GameObject _root = new GameObject("FlowAvatar");

            public FlowAvatar()
            {
                Outputs = new DerivedOutputs(new AvatarDimensions(1.7f, 0.45f), Array.Empty<BodyCapsule>());
                Reference = AvatarReference.Create(new AvatarSourceId("test"), new CharacterId("c"), new OutfitId("o"), new PoseId("p"));
            }

            public AvatarReference Reference { get; }
            public ICapabilitySet Capabilities => CapabilitySet.Empty;
            public Transform Root => _root != null ? _root.transform : null;
            public AvatarActivity Activity => AvatarActivity.None;
            public AvatarFault Fault => AvatarFault.None;
            public DerivedOutputs Outputs { get; }
            public IReadOnlyList<IAvatarSurface> Surfaces => Array.Empty<IAvatarSurface>();
            public event Action<IAvatarInstance> StateChanged;
            public ApplyResult Apply(AvatarReference target) => ApplyResult.Rejected;

            public bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet
            {
                facet = null;
                return false;
            }

            public void Dispose()
            {
                StateChanged = null;
                if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            }
        }

        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private FunnelAnalytics _funnel;
        private FakeClock _clock;
        private FlowAvatar _avatar;
        private Camera _camera;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _clock = new FakeClock();
            _funnel = new FunnelAnalytics(_analytics, new FunnelMilestones(), () => _clock.Now);
            _avatar = new FlowAvatar();
            _camera = Own(new GameObject("Camera")).AddComponent<Camera>();
        }

        [TearDown]
        public void TearDown()
        {
            _avatar.Dispose();
            foreach (var obj in _owned) if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
            _owned.Clear();
        }

        private T Own<T>(T obj) where T : UnityEngine.Object
        {
            _owned.Add(obj);
            return obj;
        }

        private CaptureService Capture() =>
            new CaptureService(new CaptureAllowance(new EngagementState(), _clock), null, new WatermarkSettings(),
                new RecordingShareSheet(), new FakeFrameRenderer());

        [Test]
        public void Launch_plane_placement_photo_runs_without_a_device()
        {
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid));
            using (var bridge = new ArAnalyticsBridge(session, _funnel, _analytics))
            {
                var placement = new ArPlacement();
                var captureBridge = new CaptureAnalyticsBridge(_analytics, new FunnelMilestones());

                _funnel.AppOpen();
                session.Start();
                Assert.AreEqual(ArSessionState.Searching, session.State);

                _clock.Now = _clock.Now.AddSeconds(6);
                var floor = session.DiscoverPlane(ArPlaneKind.Floor);
                Assert.AreEqual(ArSessionState.Tracking, session.State);

                // Auto-placement on the first detected plane: no tap required (05 §5.3, 08 §8.7).
                Assert.AreEqual(PlacementResult.Placed, placement.Place(_avatar, floor, new Vector3(0.3f, 0.9f, 1.1f)));
                bridge.OnPlaced();
                Assert.AreEqual(0f, _avatar.Root.position.y, 1e-4f, "standing on the floor plane");

                // Pinch to scale is part of the path, not an extra: the figurine end is where most photos are taken.
                Assert.AreEqual(PlacementResult.Placed, placement.SetHeight(0.5f));
                Assert.AreEqual(0.5f / 1.7f, _avatar.Root.localScale.y, 1e-4f, "half a metre tall, from its real height");
                Assert.AreEqual(0f, _avatar.Root.position.y, 1e-4f, "scaling does not lift it off the floor");

                var outcome = Capture().Capture(_camera, 32, 32, photoUnlocked: false);
                Own(outcome.Photo);
                captureBridge.OnCaptured(outcome);
                Assert.AreEqual(CaptureStatus.Captured, outcome.Status);
            }

            _analytics.Flush();
            var names = _sink.Sent.Select(e => e.Name).ToList();
            CollectionAssert.AreEqual(
                new[] { "app_open", "ar_plane_found", "first_placement", "first_photo", "photo_exported" }, names);
            Assert.AreEqual(6000L, _sink.Sent[1].Properties["ms_since_launch"], "launch to first plane, the tracked metric");
        }

        [Test]
        public void The_same_path_on_an_unsupported_device_stops_at_launch()
        {
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Unsupported));
            var placement = new ArPlacement();

            _funnel.AppOpen();
            session.Start();

            Assert.AreEqual(ArSessionState.Unsupported, session.State);
            Assert.IsEmpty(session.Planes);
            Assert.AreEqual(PlacementResult.NotAFloor, placement.Place(_avatar, default, Vector3.zero),
                "there is no plane to stand on, and nothing pretends otherwise");
        }

        [Test]
        public void Losing_tracking_mid_session_freezes_the_placement_and_reports_it()
        {
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid));
            using (new ArAnalyticsBridge(session, _funnel, _analytics))
            {
                var placement = new ArPlacement();
                session.Start();
                var floor = session.DiscoverPlane();
                placement.Place(_avatar, floor, new Vector3(1f, 0f, 1f));
                var frozen = _avatar.Root.position;

                session.StateChanged += state => placement.SetTracking(state != ArSessionState.TrackingLost);
                session.LoseTracking();

                Assert.AreEqual(PlacementResult.TrackingLost, placement.MoveTo(new Vector3(4f, 0f, 4f)));
                Assert.AreEqual(frozen, _avatar.Root.position);

                session.RecoverTracking();
                Assert.AreEqual(PlacementResult.Placed, placement.MoveTo(new Vector3(2f, 0f, 2f)));
            }

            Assert.AreEqual(1, Flush().Count(n => n == "ar_tracking_lost"));
        }

        [Test]
        public void A_room_that_takes_a_minute_to_find_a_plane_still_completes_the_path()
        {
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid), () => _clock.Now);
            using (var bridge = new ArAnalyticsBridge(session, _funnel, _analytics))
            {
                var placement = new ArPlacement();

                _funnel.AppOpen();
                session.Start();

                _clock.Now = _clock.Now.AddSeconds(52);
                Assert.AreEqual(ArSessionState.Searching, session.State, "a slow room is not a failed session");
                Assert.AreEqual(52d, session.SearchingFor.TotalSeconds, 1e-6, "the wait is readable while it lasts");

                var floor = session.DiscoverPlane(ArPlaneKind.Floor);
                Assert.AreEqual(PlacementResult.Placed, placement.Place(_avatar, floor, Vector3.zero));
                bridge.OnPlaced();
            }

            _analytics.Flush();
            Assert.AreEqual(52000L, _sink.Sent.Single(e => e.Name == "ar_plane_found").Properties["ms_since_launch"],
                "the metric reports the wait that happened, not a convenient one");
        }

        [Test]
        public void A_floor_the_device_revises_carries_the_avatar_with_it()
        {
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid), () => _clock.Now);
            var placement = new ArPlacement();
            session.PlaneUpdated += plane => placement.OnPlaneUpdated(plane);

            session.Start();
            var floor = session.DiscoverPlane(ArPlaneKind.Floor, y: 0.4f);
            placement.Place(_avatar, floor, new Vector3(0.6f, 0.55f, 0.2f));

            session.UpdatePlane(new ArPlane(floor.Id, ArPlaneKind.Floor, new Vector3(0f, 0.36f, 0f), Quaternion.identity, new Vector2(4f, 4f)));

            Assert.AreEqual(new Vector3(0.6f, 0.36f, 0.2f), _avatar.Root.position);
        }

        private IReadOnlyList<string> Flush()
        {
            _analytics.Flush();
            return _sink.Sent.Select(e => e.Name).ToList();
        }
    }
}
