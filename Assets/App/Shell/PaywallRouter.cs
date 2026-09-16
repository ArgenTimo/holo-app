using System;
using Holostudio.App.Capture;
using Holostudio.App.Store;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Takes the three moments where the product meets a locked door and turns them into one opening of the store, each
    /// carrying its own entry point (07 §7.3 contextual paywalls, 09 §9.1 <c>store_opened</c>): the sixth photo of the
    /// day, an attempt to apply weather the account does not own, and a tap on a silhouette in the collection.
    ///
    /// Knowing which door the user came through is the difference between "the store converts badly" and "the photo
    /// limit converts and the tab does not".
    /// </summary>
    public sealed class PaywallRouter
    {
        private readonly StoreAnalyticsBridge _analytics;
        private readonly Action<PaywallTrigger> _openStore;

        public PaywallRouter(StoreAnalyticsBridge analytics, Action<PaywallTrigger> openStore)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
            _openStore = openStore ?? throw new ArgumentNullException(nameof(openStore));
        }

        /// <summary>The user opened the store themselves.</summary>
        public void OpenFromTab() => Open(PaywallTrigger.StoreTab);

        /// <summary>
        /// A capture that the daily limit refused (08 §8.2). A successful capture opens nothing: the offer appears where
        /// the limit is met, not after every photo.
        /// </summary>
        public bool OnCaptureBlocked(CaptureOutcome outcome)
        {
            if (outcome == null || outcome.Status != CaptureStatus.DailyLimitReached) return false;
            Open(PaywallTrigger.DailyPhotoLimit);
            return true;
        }

        /// <summary>An attempt to apply a weather preset the account does not own.</summary>
        public bool OnWeatherLocked(bool owned)
        {
            if (owned) return false;
            Open(PaywallTrigger.LockedWeather);
            return true;
        }

        /// <summary>A tap on a silhouette in the collection (08 §8.4). An owned row opens nothing.</summary>
        public bool OnCollectionItemTapped(CollectionItem item)
        {
            if (item == null || item.Owned) return false;
            Open(PaywallTrigger.CollectionSilhouette);
            return true;
        }

        private void Open(PaywallTrigger trigger)
        {
            _analytics.OnStoreOpened(trigger);
            _openStore(trigger);
        }
    }
}
