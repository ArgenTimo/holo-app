using System;
using System.Linq;
using System.Reflection;
using Holostudio.App.Commerce;
using NUnit.Framework;

namespace Holostudio.App.Store.Tests
{
    // 07 §7.3 four shelves, §7.5 prices from the platform, §7.6 what the store must never contain, 08 §8.4 owned items
    // stay visible.
    public sealed class StoreModelTests
    {
        private const string SkuJson = @"{""skus_version"":1,""skus"":[
            {""sku"":""char_a"",""kind"":""character""},
            {""sku"":""char_b"",""kind"":""character""},
            {""sku"":""outfit_dress"",""kind"":""outfit_mesh""},
            {""sku"":""outfit_tint"",""kind"":""outfit_texture""},
            {""sku"":""weather_rain"",""kind"":""weather_preset""},
            {""sku"":""photo_unlock"",""kind"":""photo_unlock""},
            {""sku"":""pose_pack_1"",""kind"":""pose_pack""},
            {""sku"":""bundle_starter"",""kind"":""bundle"",""contents"":[""char_a"",""weather_rain"",""photo_unlock""]}]}";

        private static readonly AccountId Account = new AccountId("acc_1");

        private JsonSkuCatalog _skus;
        private EntitlementService _entitlements;
        private DeclaredPriceSource _prices;
        private StoreModel _store;

        [SetUp]
        public void SetUp()
        {
            _skus = JsonSkuCatalog.Parse(SkuJson, out var reason);
            Assert.IsNotNull(_skus, reason);
            _entitlements = new EntitlementService(Account, _skus, new InMemoryEntitlementStore());
            _prices = new DeclaredPriceSource()
                .Add("char_a", 5.99m).Add("char_b", 5.99m)
                .Add("outfit_dress", 2.99m).Add("outfit_tint", 1.99m)
                .Add("weather_rain", 1.99m).Add("photo_unlock", 4.99m)
                .Add("bundle_starter", 9.99m);
            _store = new StoreModel(_skus, _entitlements, _prices);
        }

        private StoreItem Item(string sku) =>
            _store.Shelves().Values.SelectMany(items => items).Single(i => i.Sku.Value == sku);

        [Test]
        public void The_shelf_has_exactly_four_sections()
        {
            Assert.AreEqual(4, Enum.GetValues(typeof(StoreSection)).Length);
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(StoreSection)), _store.Shelves().Keys);
        }

        [Test]
        public void Items_land_on_the_shelf_their_kind_belongs_to()
        {
            var shelves = _store.Shelves();

            CollectionAssert.AreEquivalent(new[] { "char_a", "char_b", "bundle_starter" },
                shelves[StoreSection.Characters].Select(i => i.Sku.Value));
            CollectionAssert.AreEquivalent(new[] { "outfit_dress", "outfit_tint" }, shelves[StoreSection.Outfits].Select(i => i.Sku.Value));
            CollectionAssert.AreEquivalent(new[] { "weather_rain" }, shelves[StoreSection.Weather].Select(i => i.Sku.Value));
            CollectionAssert.AreEquivalent(new[] { "photo_unlock" }, shelves[StoreSection.PhotoUnlock].Select(i => i.Sku.Value));
        }

        [Test]
        public void Pose_packs_are_not_a_shelf_of_their_own()
        {
            Assert.IsFalse(_store.Shelves().Values.SelectMany(i => i).Any(i => i.Sku.Value == "pose_pack_1"),
                "poses are sold inside a character's screen, where they are validated (03 §3.5)");
        }

        [Test]
        public void Prices_come_from_the_platform_and_a_missing_one_is_shown_as_nothing()
        {
            Assert.AreEqual("$5.99", Item("char_a").Price.Value.Localised);

            var withoutPrices = new StoreModel(_skus, _entitlements, new DeclaredPriceSource());
            var item = withoutPrices.Shelves()[StoreSection.Characters].First();
            Assert.IsNull(item.Price, "no invented price when the platform has not answered");
        }

        [Test]
        public void The_catalog_carries_no_prices_at_all()
        {
            // Structural: prices live in the platform, so there is nowhere in the SKU data to put one (07 §7.5).
            var members = typeof(SkuDefinition).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name);

            Assert.IsFalse(members.Any(m => m.IndexOf("price", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        [Test]
        public void A_bundle_shows_its_saving_against_buying_the_parts()
        {
            // 5.99 + 1.99 + 4.99 = 12.97 against 9.99 → 23 %.
            Assert.AreEqual(23, Item("bundle_starter").BundleSavingPercent);
        }

        [Test]
        public void A_saving_is_either_true_or_absent()
        {
            var partial = new DeclaredPriceSource().Add("bundle_starter", 9.99m).Add("char_a", 5.99m); // weather and photo unlock unpriced
            var store = new StoreModel(_skus, _entitlements, partial);

            var bundle = store.Shelves()[StoreSection.Characters].Single(i => i.IsBundle);
            Assert.IsNull(bundle.BundleSavingPercent, "an unknown member price means no saving figure, not a guess");
        }

        [Test]
        public void A_bundle_that_saves_nothing_claims_nothing()
        {
            var prices = new DeclaredPriceSource()
                .Add("bundle_starter", 13.99m).Add("char_a", 5.99m).Add("weather_rain", 1.99m).Add("photo_unlock", 4.99m);

            var bundle = new StoreModel(_skus, _entitlements, prices).Shelves()[StoreSection.Characters].Single(i => i.IsBundle);

            Assert.IsNull(bundle.BundleSavingPercent);
        }

        [Test]
        public void Owned_items_stay_on_the_shelf_and_are_marked()
        {
            _entitlements.Grant(new EntitlementGrant(Account, new Sku("char_a"), ChannelId.IosIap, new TransactionId("t1"), DateTimeOffset.UtcNow));

            var characters = _store.Shelves()[StoreSection.Characters];
            Assert.IsTrue(characters.Any(i => i.Sku.Value == "char_a" && i.Owned), "bought items do not disappear (08 §8.4)");
            Assert.IsTrue(characters.Any(i => i.Sku.Value == "char_b" && !i.Owned));
        }

        [Test]
        public void Anything_worn_or_applied_can_be_previewed_before_buying()
        {
            Assert.IsTrue(Item("outfit_dress").Previewable);
            Assert.IsTrue(Item("weather_rain").Previewable);
            Assert.IsTrue(Item("char_b").Previewable);
            Assert.IsFalse(Item("photo_unlock").Previewable, "there is nothing to try on");
        }

        [Test]
        public void Restoring_purchases_is_visible()
        {
            Assert.IsTrue(_store.RestorePurchasesVisible);
        }

        [Test]
        public void The_store_has_nowhere_to_put_scarcity_or_a_subscription()
        {
            // 07 §7.6: no subscriptions, consumable currency, paid pulls, countdowns or scarcity. Absent by construction.
            // The words name the forbidden things themselves: a price's ISO currency code is not consumable currency,
            // and banning the bare word "currency" would forbid comparing two prices, which a bundle saving needs.
            var forbidden = new[]
            {
                "timer", "countdown", "expires", "deadline", "remaining", "stock", "urgency",
                "subscription", "renewal", "wallet", "balance", "gems", "coins", "credits", "tokens", "pull",
            };
            var names = typeof(StoreItem).GetProperties().Select(p => p.Name)
                .Concat(typeof(StoreModel).GetProperties().Select(p => p.Name))
                .Concat(typeof(PriceInfo).GetProperties().Select(p => p.Name))
                .ToList();

            foreach (var word in forbidden)
                Assert.IsFalse(names.Any(n => n.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0), $"'{word}' has no place in the store model");

            // The one currency in the model is the price's, as a plain code from the platform.
            Assert.AreEqual(typeof(string), typeof(PriceInfo).GetProperty(nameof(PriceInfo.Currency)).PropertyType);
            Assert.IsFalse(names.Any(n => n.IndexOf("currency", StringComparison.OrdinalIgnoreCase) >= 0 && n != nameof(PriceInfo.Currency)));
        }

        [TestCase(PaywallTrigger.StoreTab, "store_tab")]
        [TestCase(PaywallTrigger.DailyPhotoLimit, "daily_photo_limit")]
        [TestCase(PaywallTrigger.LockedWeather, "locked_weather")]
        [TestCase(PaywallTrigger.CollectionSilhouette, "collection_silhouette")]
        public void Each_paywall_entry_point_has_its_own_name(PaywallTrigger trigger, string expected)
        {
            Assert.AreEqual(expected, PaywallTriggers.EntryPoint(trigger));
        }
    }
}
