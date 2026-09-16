using System;
using Holostudio.App.Analytics;
using Holostudio.App.Store;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Reports the store (09 §9.1 Commerce). The entry point is the point: a paywall reached from the daily photo
    /// limit is a different question from a tab someone opened, and <c>locked_item_tapped</c> plus
    /// <c>store_opened(entry_point)</c> together say what to produce next (09 §9.2).
    ///
    /// Purchase attempts (<c>purchase_started</c>, <c>purchase_failed</c>) belong to billing and are not reported here
    /// because nothing can start a purchase yet.
    /// </summary>
    public sealed class StoreAnalyticsBridge
    {
        private readonly AnalyticsService _analytics;

        public StoreAnalyticsBridge(AnalyticsService analytics)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
        }

        public void OnStoreOpened(PaywallTrigger trigger) =>
            _analytics.Track(AnalyticsSchema.StoreOpened, ("entry_point", PaywallTriggers.EntryPoint(trigger)));

        /// <summary>A preview on the user's own character — the step that has to happen before buying anything worn.</summary>
        public void OnItemPreviewed(StoreItem item)
        {
            if (item == null || !item.Previewable) return;
            _analytics.Track(AnalyticsSchema.ItemPreviewed, ("sku", item.Sku.Value));
        }
    }
}
