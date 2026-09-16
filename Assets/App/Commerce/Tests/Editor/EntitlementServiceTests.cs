using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Holostudio.App.Commerce.Tests
{
    // 07 §7.1 single entitlement service; I5 / T-ENT-1 rights identical per channel; I6 / T-ENT-2 seed restore.
    public sealed class EntitlementServiceTests
    {
        private static readonly AccountId Account = new AccountId("acc_1");
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

        private const string Catalog = @"{""skus_version"":1,""skus"":[
            {""sku"":""char_free"",""kind"":""character"",""free_tier"":true},
            {""sku"":""char_paid"",""kind"":""character""},
            {""sku"":""weather_rain"",""kind"":""weather_preset""},
            {""sku"":""photo_unlock"",""kind"":""photo_unlock""},
            {""sku"":""bundle_starter"",""kind"":""bundle"",""contents"":[""char_paid"",""weather_rain"",""photo_unlock""]},
            {""sku"":""bundle_mega"",""kind"":""bundle"",""contents"":[""bundle_starter""]}]}";

        private JsonSkuCatalog _catalog;
        private InMemoryEntitlementStore _store;

        [SetUp]
        public void SetUp()
        {
            _catalog = JsonSkuCatalog.Parse(Catalog, out var reason);
            Assert.IsNotNull(_catalog, reason);
            _store = new InMemoryEntitlementStore();
        }

        private static EntitlementGrant GrantOf(string sku, ChannelId channel, string transaction, AccountId? account = null) =>
            new EntitlementGrant(account ?? Account, new Sku(sku), channel, new TransactionId(transaction), Now);

        private static readonly ChannelId[] Channels =
        {
            ChannelId.IosIap, ChannelId.AndroidIap, ChannelId.Web, ChannelId.Promo, ChannelId.Gift,
            new ChannelId("channel_added_next_year"),
        };

        [Test]
        public void Every_channel_grants_identical_rights()
        {
            // T-ENT-1: for each channel, the same grant yields exactly the same owned set on a fresh account.
            var ownedSets = new List<string[]>();
            foreach (var channel in Channels)
            {
                var service = new EntitlementService(Account, _catalog, new InMemoryEntitlementStore());
                Assert.AreEqual(GrantStatus.Granted, service.Grant(GrantOf("bundle_starter", channel, "tx_1")), channel.Value);
                ownedSets.Add(_catalog.All.Select(d => d.Sku).Where(service.Owns).Select(s => s.Value).OrderBy(s => s).ToArray());
            }

            foreach (var set in ownedSets) CollectionAssert.AreEqual(ownedSets[0], set);
            CollectionAssert.AreEquivalent(new[] { "bundle_starter", "char_free", "char_paid", "photo_unlock", "weather_rain" }, ownedSets[0]);
        }

        [Test]
        public void Free_tier_is_owned_without_any_grant()
        {
            var service = new EntitlementService(Account, _catalog, _store);

            Assert.IsTrue(service.Owns(new Sku("char_free")));
            Assert.IsFalse(service.Owns(new Sku("char_paid")));
        }

        [Test]
        public void Bundles_grant_their_contents_transitively()
        {
            var service = new EntitlementService(Account, _catalog, _store);

            service.Grant(GrantOf("bundle_mega", ChannelId.Promo, "code_42"));

            Assert.IsTrue(service.Owns(new Sku("bundle_starter")));
            Assert.IsTrue(service.Owns(new Sku("char_paid")));
            Assert.IsTrue(service.Owns(new Sku("photo_unlock")));
        }

        [Test]
        public void Reporting_the_same_transaction_again_changes_nothing()
        {
            var service = new EntitlementService(Account, _catalog, _store);
            var changes = 0;
            service.OwnershipChanged += () => changes++;

            Assert.AreEqual(GrantStatus.Granted, service.Grant(GrantOf("char_paid", ChannelId.IosIap, "tx_9")));
            Assert.AreEqual(GrantStatus.AlreadyGranted, service.Grant(GrantOf("char_paid", ChannelId.IosIap, "tx_9")));
            Assert.AreEqual(1, changes);
            Assert.AreEqual(1, _store.Load(Account).Count);
        }

        [Test]
        public void Same_transaction_id_in_another_channel_is_a_different_transaction()
        {
            var service = new EntitlementService(Account, _catalog, _store);

            Assert.AreEqual(GrantStatus.Granted, service.Grant(GrantOf("char_paid", ChannelId.IosIap, "1000")));
            Assert.AreEqual(GrantStatus.Granted, service.Grant(GrantOf("weather_rain", ChannelId.AndroidIap, "1000")));
        }

        [Test]
        public void Owning_something_twice_through_different_channels_is_still_owning_it()
        {
            var service = new EntitlementService(Account, _catalog, _store);
            service.Grant(GrantOf("char_paid", ChannelId.Gift, "gift_1"));
            var changes = 0;
            service.OwnershipChanged += () => changes++;

            Assert.AreEqual(GrantStatus.Granted, service.Grant(GrantOf("char_paid", ChannelId.Web, "web_1")));
            Assert.IsTrue(service.Owns(new Sku("char_paid")));
            Assert.AreEqual(0, changes, "ownership did not change");
        }

        [Test]
        public void Grant_for_another_account_or_unknown_sku_is_refused()
        {
            var service = new EntitlementService(Account, _catalog, _store);

            Assert.AreEqual(GrantStatus.WrongAccount, service.Grant(GrantOf("char_paid", ChannelId.Web, "t", new AccountId("acc_2"))));
            Assert.AreEqual(GrantStatus.UnknownSku, service.Grant(GrantOf("char_from_the_future", ChannelId.Web, "t2")));
            Assert.IsEmpty(_store.Load(Account));
        }

        [Test]
        public void A_new_service_on_the_same_store_restores_every_item()
        {
            // T-ENT-2 seed: after "reinstall", ownership is rebuilt from the recorded grants alone.
            var first = new EntitlementService(Account, _catalog, _store);
            first.Grant(GrantOf("bundle_starter", ChannelId.IosIap, "tx_a"));
            first.Grant(GrantOf("weather_rain", ChannelId.Promo, "promo_b"));
            var expected = _catalog.All.Select(d => d.Sku).Where(first.Owns).ToList();

            var restored = new EntitlementService(Account, _catalog, _store);

            CollectionAssert.AreEquivalent(expected, _catalog.All.Select(d => d.Sku).Where(restored.Owns));
        }

        [Test]
        public void An_item_is_unlocked_by_any_one_of_its_skus_and_an_empty_list_is_free()
        {
            var service = new EntitlementService(Account, _catalog, _store);
            var unlockedBy = new[] { new Sku("char_paid"), new Sku("bundle_starter") };

            Assert.IsTrue(service.OwnsAny(Array.Empty<Sku>()), "empty list means free");
            Assert.IsFalse(service.OwnsAny(unlockedBy));

            service.Grant(GrantOf("bundle_starter", ChannelId.IosIap, "tx_bundle"));
            Assert.IsTrue(service.OwnsAny(unlockedBy), "owning the bundle unlocks the item");
        }

        [Test]
        public void Refund_removes_the_transaction_and_recomputes_ownership()
        {
            var service = new EntitlementService(Account, _catalog, _store);
            service.Grant(GrantOf("bundle_starter", ChannelId.IosIap, "tx_bundle"));
            service.Grant(GrantOf("char_paid", ChannelId.Promo, "code_x"));
            var changes = 0;
            service.OwnershipChanged += () => changes++;

            Assert.IsTrue(service.Revoke(ChannelId.IosIap, new TransactionId("tx_bundle")));

            Assert.IsFalse(service.Owns(new Sku("bundle_starter")));
            Assert.IsFalse(service.Owns(new Sku("weather_rain")), "only the bundle unlocked it");
            Assert.IsTrue(service.Owns(new Sku("char_paid")), "still owned through the promo code");
            Assert.AreEqual(1, changes);
            Assert.AreEqual(1, _store.Load(Account).Count);
        }

        [Test]
        public void Revoking_an_unrecorded_transaction_changes_nothing()
        {
            var service = new EntitlementService(Account, _catalog, _store);
            service.Grant(GrantOf("char_paid", ChannelId.Web, "web_1"));

            Assert.IsFalse(service.Revoke(ChannelId.Web, new TransactionId("never_seen")));
            Assert.IsTrue(service.Owns(new Sku("char_paid")));
        }

        [Test]
        public void Refunded_transaction_can_be_granted_again()
        {
            var service = new EntitlementService(Account, _catalog, _store);
            service.Grant(GrantOf("char_paid", ChannelId.IosIap, "tx_1"));
            service.Revoke(ChannelId.IosIap, new TransactionId("tx_1"));

            Assert.AreEqual(GrantStatus.Granted, service.Grant(GrantOf("char_paid", ChannelId.IosIap, "tx_1")));
            Assert.IsTrue(service.Owns(new Sku("char_paid")));
        }

        [Test]
        public void Grants_for_skus_missing_from_the_catalog_are_kept_but_grant_nothing()
        {
            var store = new InMemoryEntitlementStore();
            store.TryAdd(GrantOf("char_removed_from_catalog", ChannelId.IosIap, "old_tx"));

            var service = new EntitlementService(Account, _catalog, store);

            Assert.IsFalse(service.Owns(new Sku("char_removed_from_catalog")));
            Assert.AreEqual(1, store.Load(Account).Count, "the purchase record is never dropped");
        }

        [TestCase("public bool Owns(Sku sku)")]
        [TestCase("public bool OwnsAny(IEnumerable<Sku> unlockedBy)")]
        public void Ownership_resolution_never_reads_the_channel(string signature)
        {
            // Structural guard for I5: ownership is answered from SKUs; the channel exists only in grant records.
            StringAssert.DoesNotContain("Channel", MethodBody(File.ReadAllText("Assets/App/Commerce/EntitlementService.cs"), signature));
        }

        /// <summary>The braced body of a method, found by its signature and matched brace by brace.</summary>
        private static string MethodBody(string source, string signature)
        {
            var start = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.GreaterOrEqual(start, 0, $"method '{signature}' not found");
            var open = source.IndexOf('{', start + signature.Length);
            Assert.GreaterOrEqual(open, 0);

            var depth = 0;
            for (var i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}' && --depth == 0) return source.Substring(open, i - open + 1);
            }

            throw new InvalidOperationException($"unbalanced braces after '{signature}'");
        }
    }

    public sealed class JsonSkuCatalogTests
    {
        [Test]
        public void Invalid_entries_are_skipped_and_the_rest_loads()
        {
            var skipped = new List<string>();
            var catalog = JsonSkuCatalog.Parse(@"{""skus_version"":1,""skus"":[
                {""sku"":""ok"",""kind"":""character""},
                {""sku"":""bad_kind"",""kind"":""hat""},
                {""sku"":""ok"",""kind"":""character""},
                {""sku"":""b1"",""kind"":""bundle"",""contents"":[""nope""]},
                {""sku"":""b2"",""kind"":""bundle""},
                {""sku"":""c"",""kind"":""character"",""contents"":[""ok""]}]}", out var reason, skipped);

            Assert.IsNotNull(catalog, reason);
            CollectionAssert.AreEquivalent(new[] { "ok" }, catalog.All.Select(d => d.Sku.Value));
            Assert.AreEqual(5, skipped.Count, string.Join(", ", skipped));
        }

        [TestCase(null, "missing")]
        [TestCase("{", "malformed:UnexpectedEnd")]
        [TestCase("[]", "not_object")]
        [TestCase(@"{""skus_version"":2,""skus"":[]}", "version_unsupported")]
        [TestCase(@"{""skus_version"":1}", "skus_missing")]
        public void Unusable_document_returns_null_with_reason(string json, string expected)
        {
            Assert.IsNull(JsonSkuCatalog.Parse(json, out var reason));
            Assert.AreEqual(expected, reason);
        }

        [Test]
        public void Stub_catalog_in_the_project_loads_completely()
        {
            var skipped = new List<string>();
            var catalog = JsonSkuCatalog.Parse(File.ReadAllText("Assets/App/Commerce/Stub/skus.json"), out var reason, skipped);

            Assert.IsNotNull(catalog, reason);
            CollectionAssert.IsEmpty(skipped);
            Assert.IsTrue(catalog.TryGet(new Sku("bundle_starter"), out var starter));
            Assert.AreEqual(3, starter.Contents.Count);
        }
    }
}
