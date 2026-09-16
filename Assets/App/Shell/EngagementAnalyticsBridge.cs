using System;
using Holostudio.App.Analytics;
using Holostudio.App.Commerce;
using Holostudio.App.Engagement;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Reports the collection and the daily pull (09 §9.1). <c>locked_item_tapped</c> is the demand signal that says
    /// what to produce next, so it carries the SKU that would unlock the item the user reached for.
    /// </summary>
    public sealed class EngagementAnalyticsBridge
    {
        private readonly AnalyticsService _analytics;

        public EngagementAnalyticsBridge(AnalyticsService analytics)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
        }

        public void OnCollectionOpened() => _analytics.Track(AnalyticsSchema.CollectionOpened);

        /// <summary>A tap on a silhouette. Sends one event per unlocking SKU: each is a separate thing to sell.</summary>
        public void OnLockedItemTapped(CollectionItem item)
        {
            if (item == null || item.Owned) return;
            foreach (var sku in item.UnlockedBy) _analytics.Track(AnalyticsSchema.LockedItemTapped, ("sku", sku.Value));
        }

        /// <summary>The outcome of a pull attempt, including the ones that produced nothing.</summary>
        public void OnPull(PullResult result)
        {
            switch (result.Status)
            {
                case PullStatus.Pulled:
                    _analytics.Track(AnalyticsSchema.DailyPull, ("result", result.Entry.ItemId), ("rarity", result.Entry.Rarity));
                    break;
                case PullStatus.NothingLeftToWin:
                    _analytics.Track(AnalyticsSchema.DailyPull, ("result", "nothing_left"), ("rarity", "none"));
                    break;
                case PullStatus.NoPullAvailable:
                    _analytics.Track(AnalyticsSchema.DailyPull, ("result", "no_pull_available"), ("rarity", "none"));
                    break;
            }
        }

        /// <summary>How many pulls are waiting when the user arrives: the return-driver measurement (08 §8.5).</summary>
        public void OnPullsAccumulated(int count) => _analytics.Track(AnalyticsSchema.PullsAccumulated, ("count", count));

        /// <summary>What a redeemed code granted; the channel is reported by the purchase event, not here.</summary>
        public void OnPromoRedeemed(RedeemResult result)
        {
            if (result.Status == RedeemStatus.Redeemed)
                _analytics.Track(AnalyticsSchema.PurchaseCompleted, ("sku", result.Sku.Value), ("channel", ChannelId.Promo.Value));
        }
    }
}
