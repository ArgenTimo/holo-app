using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1 entry funnel; 09 §9.2 the funnel report; 05 §5.3 launch to first placement under 60 s.
    public sealed class FunnelAnalyticsTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private FunnelMilestones _milestones;
        private DateTimeOffset _now;
        private FunnelAnalytics _funnel;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _milestones = new FunnelMilestones();
            _now = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
            _funnel = new FunnelAnalytics(_analytics, _milestones, () => _now);
        }

        private IReadOnlyList<AnalyticsEnvelope> Flush()
        {
            _analytics.Flush();
            return _sink.Sent;
        }

        [Test]
        public void The_funnel_reports_each_step_in_order()
        {
            _funnel.AppOpen();
            _funnel.OnboardingStep(0);
            _funnel.OnboardingStep(1);
            _funnel.CameraPermission("granted");
            _now = _now.AddSeconds(12.5);
            _funnel.ArPlaneFound();
            _funnel.FirstPlacement();

            var sent = Flush();
            CollectionAssert.AreEqual(
                new[] { "app_open", "onboarding_step", "onboarding_step", "camera_permission", "ar_plane_found", "first_placement" },
                sent.Select(e => e.Name));
            Assert.AreEqual(0L, sent[1].Properties["index"]);
            Assert.AreEqual(1L, sent[2].Properties["index"]);
            Assert.AreEqual("granted", sent[3].Properties["result"]);
        }

        [Test]
        public void Time_to_the_first_plane_is_measured_from_launch_not_from_ar_start()
        {
            _now = _now.AddSeconds(42);

            _funnel.ArPlaneFound();

            Assert.AreEqual(42000L, Flush().Single().Properties["ms_since_launch"]);
        }

        [Test]
        public void The_first_placement_carries_the_wait_that_produced_it()
        {
            // The headline target is launch to first placement (05 §5.3, 08 §8.7). The app knows the number; if the
            // event did not carry it, a report would have to subtract this event from an app_open — and app_open fires
            // on every return from the background, so which one is a guess.
            _now = _now.AddSeconds(41.5);

            _funnel.FirstPlacement();

            Assert.AreEqual(41500L, Flush().Single().Properties["ms_since_launch"]);
        }

        [Test]
        public void Both_durations_in_the_funnel_are_measured_from_the_same_launch()
        {
            _now = _now.AddSeconds(30);
            _funnel.ArPlaneFound();
            _now = _now.AddSeconds(5);
            _funnel.FirstPlacement();

            var sent = Flush();
            Assert.AreEqual(30000L, sent[0].Properties["ms_since_launch"]);
            Assert.AreEqual(35000L, sent[1].Properties["ms_since_launch"],
                "placement is later than the plane it stands on, measured from the same moment");
        }

        [Test]
        public void Once_per_install_steps_are_sent_once()
        {
            _funnel.FirstPlacement();
            _funnel.FirstPlacement();
            _funnel.AccountCreated();
            _funnel.AccountCreated();

            CollectionAssert.AreEqual(new[] { "first_placement", "account_created" }, Flush().Select(e => e.Name));
        }

        [Test]
        public void Milestones_survive_a_new_producer_within_the_same_install()
        {
            _funnel.FirstPlacement();

            // A new session in the same install: the flags come back with the app state.
            new FunnelAnalytics(_analytics, _milestones, () => _now).FirstPlacement();

            CollectionAssert.AreEqual(new[] { "first_placement" }, Flush().Select(e => e.Name));
        }

        [Test]
        public void Repeatable_steps_are_reported_every_time()
        {
            _funnel.AppOpen();
            _funnel.AppOpen();
            _funnel.RestorePurchases();
            _funnel.ArPlaneFound();
            _funnel.ArPlaneFound();

            CollectionAssert.AreEqual(
                new[] { "app_open", "app_open", "restore_purchases", "ar_plane_found", "ar_plane_found" },
                Flush().Select(e => e.Name));
        }

        [TestCase("denied")]
        [TestCase("dismissed")]
        [TestCase(null)]
        public void A_permission_outcome_is_always_recorded(string result)
        {
            _funnel.CameraPermission(result);

            var sent = Flush().Single();
            Assert.AreEqual("camera_permission", sent.Name);
            Assert.AreEqual(result ?? "unknown", sent.Properties["result"]);
        }
    }
}
