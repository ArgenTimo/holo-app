using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Holostudio.App.Analytics.Tests
{
    // 09 §9.1 event model, §9.3 rules; I7 / T-ANA-1 analytics failure never affects behaviour.
    public sealed class AnalyticsServiceTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public Exception Throw;

            public void Send(IReadOnlyList<AnalyticsEnvelope> batch)
            {
                if (Throw != null) throw Throw;
                Sent.AddRange(batch);
            }
        }

        private RecordingSink _sink;
        private List<string> _diagnostics;
        private AnalyticsService _analytics;
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _diagnostics = new List<string>();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c7", "Pixel 6"), () => Now, diagnostics: _diagnostics.Add);
        }

        [Test]
        public void Every_event_carries_tier_app_version_and_catalog_version()
        {
            _analytics.Track(AnalyticsSchema.AppOpen);
            _analytics.Context = new AnalyticsContext("low", "0.1.0", "c8", "Pixel 6", accountId: "acc_1");
            _analytics.Track(AnalyticsSchema.WeatherApplied, ("preset", "rain"));
            _analytics.Flush();

            Assert.AreEqual(2, _sink.Sent.Count);
            Assert.AreEqual("mid", _sink.Sent[0].Context.DeviceTier);
            Assert.AreEqual("c7", _sink.Sent[0].Context.CatalogVersion);
            Assert.AreEqual("low", _sink.Sent[1].Context.DeviceTier);
            Assert.AreEqual("c8", _sink.Sent[1].Context.CatalogVersion);
            Assert.AreEqual("0.1.0", _sink.Sent[1].Context.AppVersion);
            Assert.AreEqual(Now, _sink.Sent[1].Timestamp);
        }

        [Test]
        public void Throwing_sink_never_reaches_the_caller()
        {
            // T-ANA-1
            _sink.Throw = new InvalidOperationException("backend down");
            _analytics.Track(AnalyticsSchema.PurchaseCompleted, ("sku", "char_a"), ("channel", "ios_iap"));

            Assert.DoesNotThrow(() => _analytics.Flush());
            Assert.AreEqual(1, _analytics.FailedSends);
            Assert.AreEqual(0, _analytics.Pending, "a failed batch is not retried in a loop");

            _sink.Throw = null;
            _analytics.Track(AnalyticsSchema.AppOpen);
            _analytics.Flush();
            Assert.AreEqual(1, _sink.Sent.Count, "analytics keeps working after a failure");
        }

        [Test]
        public void Throwing_diagnostics_callback_is_contained_too()
        {
            var analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c7", "m"), diagnostics: _ => throw new Exception("logger broken"));

            Assert.DoesNotThrow(() => analytics.Track("not_an_event"));
            Assert.DoesNotThrow(() => analytics.Track(AnalyticsSchema.OnboardingStep, ("index", "three")));
        }

        [Test]
        public void Unknown_event_is_not_sent_and_reported_once()
        {
            _analytics.Track("user_email_entered", ("email", "someone@example.com"));
            _analytics.Track("user_email_entered");
            _analytics.Flush();

            Assert.IsEmpty(_sink.Sent);
            Assert.AreEqual(1, _diagnostics.Count(d => d.StartsWith("unknown_event", StringComparison.Ordinal)));
            Assert.IsFalse(_diagnostics.Any(d => d.Contains("someone@example.com")), "diagnostics never echo values");
        }

        [Test]
        public void Undeclared_property_is_dropped_before_leaving_the_device()
        {
            _analytics.Track(AnalyticsSchema.LockedItemTapped, ("sku", "weather_snow"), ("user_name", "Alex"));
            _analytics.Flush();

            var properties = _sink.Sent.Single().Properties;
            CollectionAssert.AreEquivalent(new[] { "sku" }, properties.Keys);
        }

        [Test]
        public void Property_of_the_wrong_type_is_dropped()
        {
            _analytics.Track(AnalyticsSchema.PullsAccumulated, ("count", "5"));
            _analytics.Track(AnalyticsSchema.SessionEnd, ("duration_s", double.NaN));
            _analytics.Flush();

            Assert.IsTrue(_sink.Sent.All(e => e.Properties.Count == 0));
        }

        [Test]
        public void Numeric_properties_are_normalised()
        {
            _analytics.Track(AnalyticsSchema.OnboardingStep, ("index", 3));
            _analytics.Track(AnalyticsSchema.SessionEnd, ("duration_s", 241));
            _analytics.Flush();

            Assert.AreEqual(3L, _sink.Sent[0].Properties["index"]);
            Assert.AreEqual(241d, _sink.Sent[1].Properties["duration_s"]);
        }

        [Test]
        public void Queue_is_bounded_and_drops_the_oldest()
        {
            var analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c7", "m"), capacity: 3);
            for (var i = 0; i < 5; i++) analytics.Track(AnalyticsSchema.OnboardingStep, ("index", i));
            analytics.Flush();

            Assert.AreEqual(2, analytics.Dropped);
            CollectionAssert.AreEqual(new[] { 2L, 3L, 4L }, _sink.Sent.Select(e => e.Properties["index"]));
        }

        [Test]
        public void Schema_covers_every_event_named_in_the_specification()
        {
            var specified = new[]
            {
                "app_open", "onboarding_step", "camera_permission", "ar_plane_found", "first_placement", "first_photo", "account_created",
                "session_start", "session_end", "ar_session_duration", "character_switched", "outfit_switched", "pose_switched",
                "weather_applied", "presentation_mode_changed", "glitch_triggered", "solid_mode_enabled", "store_opened",
                "item_previewed", "purchase_started", "purchase_completed", "purchase_failed", "restore_purchases",
                "collection_opened", "locked_item_tapped", "daily_pull", "pulls_accumulated", "share_initiated", "photo_exported",
                "watermark_limit_hit", "fps_sample", "thermal_state", "ar_tracking_lost", "asset_download_failed", "crash",
            };

            CollectionAssert.AreEquivalent(specified, AnalyticsSchema.EventNames);
        }

        [Test]
        public void No_schema_property_names_a_person()
        {
            var personal = new[] { "email", "name", "phone", "address", "ip", "location", "user" };
            foreach (var eventName in AnalyticsSchema.EventNames)
                foreach (var word in personal)
                    Assert.IsFalse(AnalyticsSchema.TryGetProperty(eventName, word, out _), $"{eventName}.{word}");
        }
    }
}
