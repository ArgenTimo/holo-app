using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;
using Holostudio.App.Commerce;
using Holostudio.App.Store;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 07 §7.3 contextual paywalls; 09 §9.1 store_opened(entry_point); 08 §8.2 the daily photo limit.
    public sealed class PaywallRouterTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private List<PaywallTrigger> _opened;
        private PaywallRouter _router;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _opened = new List<PaywallTrigger>();
            _router = new PaywallRouter(new StoreAnalyticsBridge(_analytics), _opened.Add);
        }

        private IReadOnlyList<string> EntryPoints()
        {
            _analytics.Flush();
            return _sink.Sent.Where(e => e.Name == "store_opened").Select(e => (string)e.Properties["entry_point"]).ToList();
        }

        private static CollectionItem Item(bool owned) =>
            new CollectionItem(CollectionItemKind.Character, "hc_1", "hc_1", owned, new[] { new Sku("char_hc_1") });

        [Test]
        public void The_daily_photo_limit_opens_the_store_from_its_own_entry_point()
        {
            var blocked = new CaptureOutcome(CaptureStatus.DailyLimitReached, null, true, 0, null);

            Assert.IsTrue(_router.OnCaptureBlocked(blocked));

            CollectionAssert.AreEqual(new[] { PaywallTrigger.DailyPhotoLimit }, _opened);
            CollectionAssert.AreEqual(new[] { "daily_photo_limit" }, EntryPoints());
        }

        [Test]
        public void A_photo_that_was_taken_opens_nothing()
        {
            var captured = new CaptureOutcome(CaptureStatus.Captured, null, true, 3, "/tmp/p.png");

            Assert.IsFalse(_router.OnCaptureBlocked(captured));
            Assert.IsFalse(_router.OnCaptureBlocked(null));

            CollectionAssert.IsEmpty(_opened, "the offer appears where the limit is met, not after every photo");
        }

        [Test]
        public void Applying_weather_the_account_does_not_own_opens_the_store()
        {
            Assert.IsTrue(_router.OnWeatherLocked(owned: false));
            Assert.IsFalse(_router.OnWeatherLocked(owned: true));

            CollectionAssert.AreEqual(new[] { "locked_weather" }, EntryPoints());
        }

        [Test]
        public void A_silhouette_opens_the_store_and_an_owned_row_does_not()
        {
            Assert.IsTrue(_router.OnCollectionItemTapped(Item(owned: false)));
            Assert.IsFalse(_router.OnCollectionItemTapped(Item(owned: true)));
            Assert.IsFalse(_router.OnCollectionItemTapped(null));

            CollectionAssert.AreEqual(new[] { "collection_silhouette" }, EntryPoints());
        }

        [Test]
        public void Every_entry_point_is_distinguishable_in_the_report()
        {
            _router.OpenFromTab();
            _router.OnWeatherLocked(owned: false);
            _router.OnCollectionItemTapped(Item(owned: false));
            _router.OnCaptureBlocked(new CaptureOutcome(CaptureStatus.DailyLimitReached, null, true, 0, null));

            CollectionAssert.AreEqual(
                new[] { "store_tab", "locked_weather", "collection_silhouette", "daily_photo_limit" },
                EntryPoints());
        }
    }
}
