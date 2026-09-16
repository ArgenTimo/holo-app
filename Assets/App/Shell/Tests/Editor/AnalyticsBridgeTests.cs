using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;
using Holostudio.App.Commerce;
using Holostudio.App.Engagement;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1: capture, virality, collection and daily pull events, bound to the modules by the shell.
    public sealed class AnalyticsBridgeTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
        }

        private IReadOnlyList<AnalyticsEnvelope> Flush()
        {
            _analytics.Flush();
            return _sink.Sent;
        }

        private static CaptureOutcome Captured(bool watermarked) =>
            new CaptureOutcome(CaptureStatus.Captured, null, watermarked, 4, "/tmp/photo.png");

        [Test]
        public void First_photo_is_reported_once_and_every_photo_reports_its_watermark()
        {
            var bridge = new CaptureAnalyticsBridge(_analytics, new FunnelMilestones());

            bridge.OnCaptured(Captured(watermarked: true));
            bridge.OnCaptured(Captured(watermarked: false));

            var sent = Flush();
            CollectionAssert.AreEqual(new[] { "first_photo", "photo_exported", "photo_exported" }, sent.Select(e => e.Name));
            Assert.AreEqual(true, sent[1].Properties["watermarked"]);
            Assert.AreEqual(false, sent[2].Properties["watermarked"]);
        }

        [Test]
        public void Reaching_the_daily_limit_is_its_own_event_and_not_a_photo()
        {
            var bridge = new CaptureAnalyticsBridge(_analytics, new FunnelMilestones());

            bridge.OnCaptured(new CaptureOutcome(CaptureStatus.DailyLimitReached, null, true, 0, null));
            bridge.OnCaptured(new CaptureOutcome(CaptureStatus.NotReady, null, false, 5, null));

            CollectionAssert.AreEqual(new[] { "watermark_limit_hit" }, Flush().Select(e => e.Name));
        }

        [Test]
        public void Sharing_reports_how_not_to_whom()
        {
            var bridge = new CaptureAnalyticsBridge(_analytics, new FunnelMilestones());

            bridge.OnShared(null);

            var sent = Flush().Single();
            Assert.AreEqual("share_initiated", sent.Name);
            Assert.AreEqual("system_sheet", sent.Properties["type"]);
            CollectionAssert.AreEquivalent(new[] { "type" }, sent.Properties.Keys);
        }

        [Test]
        public void A_tap_on_a_silhouette_reports_every_sku_that_would_unlock_it()
        {
            var bridge = new EngagementAnalyticsBridge(_analytics);
            var locked = new CollectionItem(CollectionItemKind.Character, "hc_1", "hc_1", false,
                new[] { new Sku("char_hc_1"), new Sku("bundle_starter") });
            var owned = new CollectionItem(CollectionItemKind.Character, "hc_free", "hc_free", true, new Sku[0]);

            bridge.OnLockedItemTapped(locked);
            bridge.OnLockedItemTapped(owned);

            var skus = Flush().Where(e => e.Name == "locked_item_tapped").Select(e => (string)e.Properties["sku"]);
            CollectionAssert.AreEqual(new[] { "char_hc_1", "bundle_starter" }, skus);
        }

        [Test]
        public void Pull_outcomes_are_all_reported_including_the_empty_ones()
        {
            var bridge = new EngagementAnalyticsBridge(_analytics);
            var entry = new PullPoolEntry("weather_snow", PullItemKind.WeatherPreset, "rare", 10);

            bridge.OnPull(new PullResult(PullStatus.Pulled, entry));
            bridge.OnPull(new PullResult(PullStatus.NothingLeftToWin, null));
            bridge.OnPull(new PullResult(PullStatus.NoPullAvailable, null));
            bridge.OnPullsAccumulated(3);

            var sent = Flush();
            CollectionAssert.AreEqual(new[] { "daily_pull", "daily_pull", "daily_pull", "pulls_accumulated" }, sent.Select(e => e.Name));
            Assert.AreEqual("weather_snow", sent[0].Properties["result"]);
            Assert.AreEqual("rare", sent[0].Properties["rarity"]);
            Assert.AreEqual("nothing_left", sent[1].Properties["result"]);
            Assert.AreEqual(3L, sent[3].Properties["count"]);
        }

        [Test]
        public void A_redeemed_code_is_reported_as_a_purchase_on_the_promo_channel()
        {
            var bridge = new EngagementAnalyticsBridge(_analytics);

            bridge.OnPromoRedeemed(new RedeemResult(RedeemStatus.Redeemed, new Sku("weather_rain")));
            bridge.OnPromoRedeemed(new RedeemResult(RedeemStatus.AlreadyRedeemed, new Sku("weather_rain")));
            bridge.OnPromoRedeemed(new RedeemResult(RedeemStatus.UnknownCode, default));

            var sent = Flush().Single();
            Assert.AreEqual("purchase_completed", sent.Name);
            Assert.AreEqual("weather_rain", sent.Properties["sku"]);
            Assert.AreEqual("promo", sent.Properties["channel"]);
        }
    }
}
