using System;
using System.Collections.Generic;
using Holostudio.App.Commerce;

namespace Holostudio.App.Store
{
    /// <summary>
    /// The four shelves of the pre-MVP store (07 §7.3). Four converts better than twenty, so the set is closed and a
    /// test holds it closed.
    /// </summary>
    public enum StoreSection
    {
        Characters = 0,
        Outfits = 1,
        Weather = 2,
        PhotoUnlock = 3,
    }

    /// <summary>
    /// A price as the platform reports it: the localised string to show, and the amount and currency to compute a
    /// bundle's saving. Prices never come from the catalog — the catalog knows SKU ids, the store knows prices.
    /// </summary>
    public readonly struct PriceInfo
    {
        public PriceInfo(string localised, decimal amount, string currency)
        {
            Localised = localised ?? string.Empty;
            Amount = amount;
            Currency = currency ?? string.Empty;
        }

        /// <summary>Formatted by the platform for the user's region (07 §7.5).</summary>
        public string Localised { get; }

        public decimal Amount { get; }
        public string Currency { get; }
    }

    /// <summary>
    /// Where prices come from: the platform's store, asked at runtime. Regional pricing is the platform's tiers, not a
    /// table in this repository (07 §7.5).
    /// </summary>
    public interface IPriceSource
    {
        bool TryGetPrice(Sku sku, out PriceInfo price);
    }

    /// <summary>Prices stated outright: the development and test source, and the shape the platform adapter returns.</summary>
    public sealed class DeclaredPriceSource : IPriceSource
    {
        private readonly Dictionary<Sku, PriceInfo> _prices = new Dictionary<Sku, PriceInfo>();

        public DeclaredPriceSource Add(string sku, decimal amount, string currency = "USD", string localised = null)
        {
            var value = new Sku(sku);
            _prices[value] = new PriceInfo(localised ?? $"${amount:0.00}", amount, currency);
            return this;
        }

        public bool TryGetPrice(Sku sku, out PriceInfo price) => _prices.TryGetValue(sku, out price);
    }

    /// <summary>
    /// Why the store was opened. The entry point is recorded separately (09 §9.1 <c>store_opened</c>) because a paywall
    /// that appears in context converts differently from a tab, and the difference is the thing worth knowing.
    /// </summary>
    public enum PaywallTrigger
    {
        /// <summary>The user opened the store themselves.</summary>
        StoreTab = 0,

        /// <summary>The sixth photo of the day on the free tier (08 §8.2).</summary>
        DailyPhotoLimit = 1,

        /// <summary>A weather preset the account does not own.</summary>
        LockedWeather = 2,

        /// <summary>A silhouette in the collection (08 §8.4).</summary>
        CollectionSilhouette = 3,
    }

    public static class PaywallTriggers
    {
        /// <summary>The value carried by <c>store_opened(entry_point)</c>.</summary>
        public static string EntryPoint(PaywallTrigger trigger)
        {
            switch (trigger)
            {
                case PaywallTrigger.DailyPhotoLimit: return "daily_photo_limit";
                case PaywallTrigger.LockedWeather: return "locked_weather";
                case PaywallTrigger.CollectionSilhouette: return "collection_silhouette";
                default: return "store_tab";
            }
        }
    }

    /// <summary>One row of a shelf.</summary>
    public sealed class StoreItem
    {
        public StoreItem(Sku sku, StoreSection section, bool owned, PriceInfo? price, bool previewable,
            IReadOnlyList<Sku> contents, int? bundleSavingPercent)
        {
            Sku = sku;
            Section = section;
            Owned = owned;
            Price = price;
            Previewable = previewable;
            Contents = contents ?? Array.Empty<Sku>();
            BundleSavingPercent = bundleSavingPercent;
        }

        public Sku Sku { get; }
        public StoreSection Section { get; }

        /// <summary>Owned items stay on the shelf, marked: the collection should be seen growing (08 §8.4).</summary>
        public bool Owned { get; }

        /// <summary>Null when the platform has not returned a price; the row shows no price rather than a made-up one.</summary>
        public PriceInfo? Price { get; }

        /// <summary>Anything worn or applied must be previewable on the user's own character before purchase.</summary>
        public bool Previewable { get; }

        /// <summary>For a bundle: what it contains.</summary>
        public IReadOnlyList<Sku> Contents { get; }

        /// <summary>For a bundle with every member priced: the saving against buying them separately.</summary>
        public int? BundleSavingPercent { get; }

        public bool IsBundle => Contents.Count > 0;
    }
}
