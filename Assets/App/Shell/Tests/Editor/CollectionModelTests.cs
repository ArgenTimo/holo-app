using System.Linq;
using Holostudio.App.Catalog;
using Holostudio.App.Commerce;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 08 §8.4 collection screen; 03 §3.9 unlocked_by; 02 §2.3 rule 5 filtering happens at the shell.
    public sealed class CollectionModelTests
    {
        private const string SkuCatalogJson = @"{""skus_version"":1,""skus"":[
            {""sku"":""char_paid"",""kind"":""character""},
            {""sku"":""outfit_dress"",""kind"":""outfit_mesh""},
            {""sku"":""bundle_starter"",""kind"":""bundle"",""contents"":[""char_paid""]}]}";

        private static readonly AccountId Account = new AccountId("acc_1");

        private sealed class NullDiagnostics : ICatalogDiagnostics
        {
            public void Warn(string code, string detail) { }
        }

        private static CatalogManifest Manifest(string minAppVersion = "0.1.0") =>
            CatalogManifestParser.Parse(
                "{\"manifest_version\":1,\"catalog_version\":\"c1\",\"characters\":[" +
                "{\"character_id\":\"hc_free\",\"capabilities\":[],\"min_app_version\":\"0.1.0\",\"unlocked_by\":[]," +
                "\"outfits\":[{\"outfit_id\":\"free_look\",\"kind\":\"texture\"}," +
                "{\"outfit_id\":\"dress\",\"kind\":\"mesh\",\"unlocked_by\":[\"outfit_dress\"]}]," +
                "\"available_poses\":[\"p1\"],\"bundle_ref\":\"b\",\"content_hash\":\"h\"}," +
                "{\"character_id\":\"hc_paid\",\"capabilities\":[],\"min_app_version\":\"" + minAppVersion + "\"," +
                "\"unlocked_by\":[\"char_paid\",\"bundle_starter\"]," +
                "\"outfits\":[{\"outfit_id\":\"paid_default\",\"kind\":\"texture\"}]," +
                "\"available_poses\":[\"p1\"],\"bundle_ref\":\"b\",\"content_hash\":\"h\"}]}",
                new CatalogSession(new NullDiagnostics())).Manifest;

        private static EntitlementService Entitlements(out InMemoryEntitlementStore store)
        {
            store = new InMemoryEntitlementStore();
            return new EntitlementService(Account, JsonSkuCatalog.Parse(SkuCatalogJson, out _), store);
        }

        private static CollectionItem Item(System.Collections.Generic.IReadOnlyList<CollectionItem> collection, string id) =>
            collection.Single(i => i.Id == id);

        [Test]
        public void Free_items_are_owned_and_paid_ones_are_silhouettes()
        {
            var entitlements = Entitlements(out _);

            var collection = CollectionModel.Build(Manifest(), entitlements, new AppVersion(0, 1, 0));

            Assert.IsTrue(Item(collection, "hc_free").Owned);
            Assert.IsFalse(Item(collection, "hc_free").ShowAsSilhouette);
            Assert.IsFalse(Item(collection, "hc_paid").Owned);
            Assert.IsTrue(Item(collection, "hc_paid").ShowAsSilhouette);
            CollectionAssert.AreEqual(new[] { "char_paid", "bundle_starter" }, Item(collection, "hc_paid").UnlockedBy.Select(s => s.Value));
        }

        [Test]
        public void Any_unlocking_sku_is_enough()
        {
            var entitlements = Entitlements(out _);
            entitlements.Grant(new EntitlementGrant(Account, new Sku("bundle_starter"), ChannelId.IosIap, new TransactionId("t1"), System.DateTimeOffset.UtcNow));

            var collection = CollectionModel.Build(Manifest(), entitlements, new AppVersion(0, 1, 0));

            Assert.IsTrue(Item(collection, "hc_paid").Owned, "the bundle unlocks the character");
            Assert.IsTrue(Item(collection, "paid_default").Owned, "a free outfit on an owned character");
        }

        [Test]
        public void An_outfit_needs_its_character_as_well_as_its_own_sku()
        {
            var entitlements = Entitlements(out _);
            entitlements.Grant(new EntitlementGrant(Account, new Sku("outfit_dress"), ChannelId.Web, new TransactionId("t2"), System.DateTimeOffset.UtcNow));

            var collection = CollectionModel.Build(Manifest(), entitlements, new AppVersion(0, 1, 0));

            Assert.IsTrue(Item(collection, "dress").Owned, "its character is free");
            Assert.IsFalse(Item(collection, "paid_default").Owned, "the character is not owned");
        }

        [Test]
        public void A_refund_puts_the_item_back_behind_a_silhouette()
        {
            var entitlements = Entitlements(out _);
            entitlements.Grant(new EntitlementGrant(Account, new Sku("char_paid"), ChannelId.IosIap, new TransactionId("t3"), System.DateTimeOffset.UtcNow));
            Assert.IsTrue(Item(CollectionModel.Build(Manifest(), entitlements, new AppVersion(0, 1, 0)), "hc_paid").Owned);

            entitlements.Revoke(ChannelId.IosIap, new TransactionId("t3"));

            var collection = CollectionModel.Build(Manifest(), entitlements, new AppVersion(0, 1, 0));
            Assert.IsFalse(Item(collection, "hc_paid").Owned);
            CollectionAssert.AreEqual(new[] { "hc_free" }, CollectionModel.OwnedCharacters(collection));
        }

        [Test]
        public void Entries_the_client_cannot_render_are_left_out_of_the_collection()
        {
            var collection = CollectionModel.Build(Manifest("9.0.0"), Entitlements(out _), new AppVersion(0, 1, 0));

            CollectionAssert.AreEqual(new[] { "hc_free", "free_look", "dress" }, collection.Select(i => i.Id));
        }
    }
}
