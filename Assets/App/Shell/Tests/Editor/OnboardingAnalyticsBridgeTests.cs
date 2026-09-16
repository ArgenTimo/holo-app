using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Onboarding;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1 entry funnel: onboarding_step per screen, camera_permission with its outcome.
    public sealed class OnboardingAnalyticsBridgeTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private static readonly string[] Starters = { "hc_a", "hc_b" };

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private OnboardingFlow _flow;
        private OnboardingAnalyticsBridge _bridge;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _flow = new OnboardingFlow(new OnboardingState(), Starters);
            _bridge = new OnboardingAnalyticsBridge(_flow, new FunnelAnalytics(_analytics, new FunnelMilestones()));
        }

        [TearDown]
        public void TearDown() => _bridge.Dispose();

        private IReadOnlyList<AnalyticsEnvelope> Flush()
        {
            _analytics.Flush();
            return _sink.Sent;
        }

        [Test]
        public void Each_screen_before_the_camera_is_reported_by_index()
        {
            _flow.Begin();
            _bridge.ReportFirstScreen();
            _flow.ContinueFromWelcome();
            _flow.ChooseCharacter(Starters[0]);

            var steps = Flush().Where(e => e.Name == "onboarding_step").Select(e => e.Properties["index"]).ToList();
            CollectionAssert.AreEqual(new[] { 0L, 1L, 2L }, steps);
        }

        [Test]
        public void States_that_are_not_screens_are_not_counted_as_steps()
        {
            _flow.Begin();
            _flow.ContinueFromWelcome();
            _flow.ChooseCharacter(Starters[0]);
            _flow.CameraPermissionResult(granted: true);
            _flow.AvatarPlaced();
            _flow.PhotoTaken();

            Assert.AreEqual(2, Flush().Count(e => e.Name == "onboarding_step"),
                "placing, the first frame and the finished state are not screens the user is shown");
            Assert.AreEqual(-1, OnboardingAnalyticsBridge.ScreenIndex(OnboardingStep.Placing));
        }

        [Test]
        public void Granting_the_camera_is_reported()
        {
            _flow.Begin();
            _flow.ContinueFromWelcome();
            _flow.ChooseCharacter(Starters[0]);
            _flow.CameraPermissionResult(granted: true);

            var permission = Flush().Single(e => e.Name == "camera_permission");
            Assert.AreEqual("granted", permission.Properties["result"]);
        }

        [Test]
        public void Refusing_the_camera_is_reported_and_so_is_the_retry()
        {
            _flow.Begin();
            _flow.ContinueFromWelcome();
            _flow.ChooseCharacter(Starters[0]);
            _flow.CameraPermissionResult(granted: false);
            _flow.RetryCameraPermission();
            _flow.CameraPermissionResult(granted: true);

            var results = Flush().Where(e => e.Name == "camera_permission").Select(e => (string)e.Properties["result"]).ToList();
            CollectionAssert.AreEqual(new[] { "denied", "granted" }, results);
        }

        [Test]
        public void A_returning_user_who_skips_onboarding_reports_no_screens()
        {
            var state = new OnboardingState { completed = true };
            var flow = new OnboardingFlow(state, Starters);
            using (new OnboardingAnalyticsBridge(flow, new FunnelAnalytics(_analytics, new FunnelMilestones())))
            {
                flow.Begin();
            }

            CollectionAssert.IsEmpty(Flush().Where(e => e.Name == "onboarding_step"));
        }

        [Test]
        public void A_disposed_bridge_stops_reporting()
        {
            _flow.Begin();
            _bridge.Dispose();
            _flow.ContinueFromWelcome();

            CollectionAssert.IsEmpty(Flush());
        }
    }
}
