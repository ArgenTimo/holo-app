using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Commerce;
using Holostudio.App.Store;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1 Commerce: store_opened(entry_point) and item_previewed(sku).
    public sealed class StoreAnalyticsBridgeTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private StoreAnalyticsBridge _bridge;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _bridge = new StoreAnalyticsBridge(_analytics);
        }

        private static StoreItem Item(string sku, StoreSection section) =>
            new StoreItem(new Sku(sku), section, owned: false, price: null, previewable: section != StoreSection.PhotoUnlock,
                contents: null, bundleSavingPercent: null);

        [Test]
        public void Each_way_into_the_store_is_reported_as_its_own_entry_point()
        {
            _bridge.OnStoreOpened(PaywallTrigger.DailyPhotoLimit);
            _bridge.OnStoreOpened(PaywallTrigger.CollectionSilhouette);
            _bridge.OnStoreOpened(PaywallTrigger.StoreTab);

            _analytics.Flush();
            CollectionAssert.AreEqual(
                new[] { "daily_photo_limit", "collection_silhouette", "store_tab" },
                _sink.Sent.Select(e => (string)e.Properties["entry_point"]));
            Assert.IsTrue(_sink.Sent.All(e => e.Name == "store_opened"));
        }

        [Test]
        public void Previewing_reports_the_sku_and_only_for_things_that_can_be_previewed()
        {
            _bridge.OnItemPreviewed(Item("outfit_dress", StoreSection.Outfits));
            _bridge.OnItemPreviewed(Item("photo_unlock", StoreSection.PhotoUnlock));
            _bridge.OnItemPreviewed(null);

            _analytics.Flush();
            var previews = _sink.Sent.Where(e => e.Name == "item_previewed").ToList();
            Assert.AreEqual(1, previews.Count);
            Assert.AreEqual("outfit_dress", previews[0].Properties["sku"]);
        }
    }
}
