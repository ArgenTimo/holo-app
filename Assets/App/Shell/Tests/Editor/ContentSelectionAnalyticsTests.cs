using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.Avatar.Core;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1 Engagement: character_switched, outfit_switched, pose_switched, weather_applied(preset).
    public sealed class ContentSelectionAnalyticsTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private ContentSelectionAnalytics _selection;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _selection = new ContentSelectionAnalytics(_analytics);
        }

        private IReadOnlyList<string> Flush()
        {
            _analytics.Flush();
            return _sink.Sent.Select(e => e.Name).ToList();
        }

        private static AvatarReference Reference(string character = "hc_1", string outfit = "o1", string pose = "p1") =>
            AvatarReference.Create(new AvatarSourceId("baked"), new CharacterId(character), new OutfitId(outfit), new PoseId(pose));

        [Test]
        public void An_outfit_change_reports_only_the_outfit()
        {
            _selection.OnReferenceApplied(Reference(), Reference(outfit: "o2"));

            CollectionAssert.AreEqual(new[] { "outfit_switched" }, Flush());
        }

        [Test]
        public void A_pose_change_reports_only_the_pose()
        {
            _selection.OnReferenceApplied(Reference(), Reference(pose: "p2"));

            CollectionAssert.AreEqual(new[] { "pose_switched" }, Flush());
        }

        [Test]
        public void Changing_both_outfit_and_pose_reports_both()
        {
            _selection.OnReferenceApplied(Reference(), Reference(outfit: "o2", pose: "p2"));

            CollectionAssert.AreEqual(new[] { "outfit_switched", "pose_switched" }, Flush());
        }

        [Test]
        public void A_character_change_counts_once_even_though_everything_changed()
        {
            _selection.OnReferenceApplied(Reference(), Reference("hc_2", "o9", "p9"));

            CollectionAssert.AreEqual(new[] { "character_switched" }, Flush());
        }

        [Test]
        public void An_unchanged_reference_or_a_first_placement_reports_nothing()
        {
            _selection.OnReferenceApplied(Reference(), Reference());
            _selection.OnReferenceApplied(null, Reference());
            _selection.OnReferenceApplied(Reference(), null);

            CollectionAssert.IsEmpty(Flush());
        }

        [Test]
        public void Weather_reports_the_preset_that_was_applied()
        {
            _selection.OnWeatherApplied("rain");
            _selection.OnWeatherApplied(null);

            _analytics.Flush();
            CollectionAssert.AreEqual(new[] { "weather_applied", "weather_applied" }, _sink.Sent.Select(e => e.Name));
            Assert.AreEqual("rain", _sink.Sent[0].Properties["preset"]);
            Assert.AreEqual("unknown", _sink.Sent[1].Properties["preset"]);
        }
    }
}
