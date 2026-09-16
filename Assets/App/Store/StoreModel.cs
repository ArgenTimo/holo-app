using System;
using System.Collections.Generic;
using Holostudio.App.Commerce;

namespace Holostudio.App.Store
{
    /// <summary>
    /// The store shelf: what is for sale, at what price, already owned or not. Four sections and no more (07 §7.3).
    ///
    /// Deliberately absent, and absent by construction rather than by discipline: subscriptions, consumable currency,
    /// paid pulls, countdown timers and any notion of scarcity (07 §7.6). There is nowhere in this model to put them.
    /// </summary>
    public sealed class StoreModel
    {
        private readonly ISkuCatalog _skus;
        private readonly EntitlementService _entitlements;
        private readonly IPriceSource _prices;

        public StoreModel(ISkuCatalog skus, EntitlementService entitlements, IPriceSource prices)
        {
            _skus = skus ?? throw new ArgumentNullException(nameof(skus));
            _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
            _prices = prices ?? throw new ArgumentNullException(nameof(prices));
        }

        /// <summary>Restoring purchases is a visible action, not something buried in settings (07 §7.1).</summary>
        public bool RestorePurchasesVisible => true;

        /// <summary>The shelves, in display order, each with its items. Sections with nothing to show are still listed.</summary>
        public IReadOnlyDictionary<StoreSection, IReadOnlyList<StoreItem>> Shelves()
        {
            var shelves = new Dictionary<StoreSection, List<StoreItem>>
            {
                [StoreSection.Characters] = new List<StoreItem>(),
                [StoreSection.Outfits] = new List<StoreItem>(),
                [StoreSection.Weather] = new List<StoreItem>(),
                [StoreSection.PhotoUnlock] = new List<StoreItem>(),
            };

            foreach (var definition in _skus.All)
            {
                var section = SectionOf(definition);
                if (section == null) continue;
                shelves[section.Value].Add(Item(definition, section.Value));
            }

            var result = new Dictionary<StoreSection, IReadOnlyList<StoreItem>>();
            foreach (var pair in shelves) result[pair.Key] = pair.Value;
            return result;
        }

        /// <summary>A bundle belongs to the shelf of what it mostly unlocks; characters win, as they are the core item.</summary>
        private StoreSection? SectionOf(SkuDefinition definition)
        {
            switch (definition.Kind)
            {
                case SkuKind.Character: return StoreSection.Characters;
                case SkuKind.OutfitTexture:
                case SkuKind.OutfitMesh: return StoreSection.Outfits;
                case SkuKind.WeatherPreset: return StoreSection.Weather;
                case SkuKind.PhotoUnlock: return StoreSection.PhotoUnlock;
                case SkuKind.Bundle: return BundleSection(definition);
                default: return null; // pose packs are sold inside a character's screen, not on a shelf of their own
            }
        }

        private StoreSection? BundleSection(SkuDefinition bundle)
        {
            var section = StoreSection.PhotoUnlock;
            var found = false;
            foreach (var content in bundle.Contents)
            {
                if (!_skus.TryGet(content, out var member)) continue;
                var memberSection = SectionOf(member);
                if (memberSection == null) continue;
                if (!found || memberSection.Value < section) section = memberSection.Value;
                found = true;
            }

            return found ? section : (StoreSection?)null;
        }

        private StoreItem Item(SkuDefinition definition, StoreSection section)
        {
            var price = _prices.TryGetPrice(definition.Sku, out var found) ? found : (PriceInfo?)null;
            return new StoreItem(
                definition.Sku,
                section,
                _entitlements.Owns(definition.Sku),
                price,
                Previewable(section),
                definition.Contents,
                Saving(definition, price));
        }

        /// <summary>
        /// Outfits and weather are worn or applied, so they must be previewable on the user's own character before
        /// purchase; a character is previewed by placing it, and photo unlock has nothing to show.
        /// </summary>
        private static bool Previewable(StoreSection section) =>
            section == StoreSection.Outfits || section == StoreSection.Weather || section == StoreSection.Characters;

        /// <summary>
        /// The saving a bundle offers against its members bought separately, in per cent. Null unless every member has
        /// a price in the same currency: a saving figure is either true or absent.
        /// </summary>
        private int? Saving(SkuDefinition definition, PriceInfo? bundlePrice)
        {
            if (definition.Kind != SkuKind.Bundle || definition.Contents.Count == 0 || bundlePrice == null) return null;

            decimal separate = 0;
            foreach (var content in definition.Contents)
            {
                if (!_prices.TryGetPrice(content, out var memberPrice)) return null;
                if (!string.Equals(memberPrice.Currency, bundlePrice.Value.Currency, StringComparison.Ordinal)) return null;
                separate += memberPrice.Amount;
            }

            if (separate <= 0 || bundlePrice.Value.Amount >= separate) return null;
            return (int)Math.Round((separate - bundlePrice.Value.Amount) / separate * 100m, MidpointRounding.AwayFromZero);
        }
    }
}
