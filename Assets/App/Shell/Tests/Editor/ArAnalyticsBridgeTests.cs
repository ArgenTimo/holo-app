using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.AR;
using Holostudio.App.Analytics;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1: ar_plane_found once per session start, ar_tracking_lost on every loss, first_placement once per install.
    public sealed class ArAnalyticsBridgeTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private FunnelAnalytics _funnel;
        private FakeArSession _session;
        private ArAnalyticsBridge _bridge;
        private DateTimeOffset _now;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _now = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
            _funnel = new FunnelAnalytics(_analytics, new FunnelMilestones(), () => _now);
            _session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid));
            _bridge = new ArAnalyticsBridge(_session, _funnel, _analytics);
        }

        [TearDown]
        public void TearDown() => _bridge.Dispose();

        private IReadOnlyList<string> Flush()
        {
            _analytics.Flush();
            return _sink.Sent.Select(e => e.Name).ToList();
        }

        [Test]
        public void The_first_plane_of_a_session_is_reported_with_the_wait_since_launch()
        {
            _session.Start();
            _now = _now.AddSeconds(8);
            _session.DiscoverPlane();
            _session.DiscoverPlane();

            _analytics.Flush();
            var planes = _sink.Sent.Where(e => e.Name == "ar_plane_found").ToList();
            Assert.AreEqual(1, planes.Count, "the event answers how long the first plane took, not how many exist");
            Assert.AreEqual(8000L, planes[0].Properties["ms_since_launch"]);
        }

        [Test]
        public void A_restarted_session_measures_the_wait_again()
        {
            _session.Start();
            _session.DiscoverPlane();
            _session.Stop();
            _session.Start();
            _session.DiscoverPlane();

            Assert.AreEqual(2, Flush().Count(n => n == "ar_plane_found"));
        }

        [Test]
        public void Every_tracking_loss_is_reported()
        {
            _session.Start();
            _session.DiscoverPlane();

            _session.LoseTracking();
            _session.RecoverTracking();
            _session.LoseTracking();

            Assert.AreEqual(2, Flush().Count(n => n == "ar_tracking_lost"));
        }

        [Test]
        public void An_unsupported_device_reports_no_plane_and_no_loss()
        {
            var unsupported = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Unsupported));
            using (new ArAnalyticsBridge(unsupported, _funnel, _analytics))
            {
                unsupported.Start();
            }

            CollectionAssert.IsEmpty(Flush());
        }

        [Test]
        public void Placement_is_reported_once_per_install()
        {
            _bridge.OnPlaced();
            _bridge.OnPlaced();

            CollectionAssert.AreEqual(new[] { "first_placement" }, Flush());
        }

        [Test]
        public void A_disposed_bridge_stops_reporting()
        {
            _bridge.Dispose();
            _session.Start();
            _session.DiscoverPlane();
            _session.LoseTracking();

            CollectionAssert.IsEmpty(Flush());
        }
    }
}
