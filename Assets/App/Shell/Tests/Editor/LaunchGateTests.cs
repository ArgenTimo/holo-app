using System.Collections.Generic;
using System.Linq;
using Holostudio.App.AR;
using Holostudio.App.Analytics;
using Holostudio.App.Onboarding;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 05 §5.6: an unsupported device is told at launch, before onboarding, and is not let in part way.
    public sealed class LaunchGateTests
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

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _flow = new OnboardingFlow(new OnboardingState(), Starters);
        }

        /// <summary>A launch, as the shell performs it: the gate decides before onboarding is allowed to start.</summary>
        private LaunchDecision Launch(ArDeviceProfile profile)
        {
            var funnel = new FunnelAnalytics(_analytics, new FunnelMilestones());
            var decision = LaunchGate.Decide(new DeclaredProfileSource(profile));
            if (decision != LaunchDecision.Proceed) return decision;

            using (var bridge = new OnboardingAnalyticsBridge(_flow, funnel))
            {
                _flow.Begin();
                bridge.ReportFirstScreen();
            }

            return decision;
        }

        private IReadOnlyList<string> Flush()
        {
            _analytics.Flush();
            return _sink.Sent.Select(e => e.Name).ToList();
        }

        [TestCase(ArDeviceTier.Low)]
        [TestCase(ArDeviceTier.Mid)]
        [TestCase(ArDeviceTier.High)]
        public void A_supported_device_proceeds_into_onboarding(ArDeviceTier tier)
        {
            var profile = tier == ArDeviceTier.Low ? ArDeviceProfile.Low
                : tier == ArDeviceTier.Mid ? ArDeviceProfile.Mid
                : ArDeviceProfile.High;

            Assert.AreEqual(LaunchDecision.Proceed, Launch(profile));
            Assert.AreEqual(OnboardingStep.Welcome, _flow.Step);
            CollectionAssert.Contains(Flush(), "onboarding_step");
        }

        [Test]
        public void An_unsupported_device_is_told_before_onboarding_rather_than_after_it()
        {
            Assert.AreEqual(LaunchDecision.Unsupported, Launch(ArDeviceProfile.Unsupported));

            Assert.AreEqual(OnboardingStep.Welcome, _flow.Step, "onboarding never started");
            CollectionAssert.IsEmpty(Flush(), "nobody was walked through screens before being refused");
        }

        [Test]
        public void The_refusal_offers_one_button_and_no_way_further_in()
        {
            // Not a reduced mode: browsing a store for a feature the device cannot run would promise that something
            // works. One button, and it neither collects anything nor promises anything.
            Assert.AreEqual(1, UiCopy.Unsupported.Actions.Count);
            Assert.AreEqual("Понятно", UiCopy.Unsupported.Actions[0]);
        }
    }
}
