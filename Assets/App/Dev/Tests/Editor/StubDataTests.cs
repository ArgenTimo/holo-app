using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Commerce;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.App.Dev.Tests
{
    /// <summary>
    /// The stub data is four files that reference each other by id — the catalog names the SKUs that unlock its entries,
    /// a bundle names the SKUs it grants, the pull pool names what can be won, and the sandbox prices them — and until
    /// now nothing compared them. A dangling id is not a crash: it is an item nobody can ever unlock, or a thing on the
    /// shelf that grants nothing when bought. That is how two sources of truth for "free" survived until they were
    /// found by hand rather than by a check.
    ///
    /// Development data only. The shipping catalog is delivered rather than committed (02 §2.5), and keeping it
    /// consistent is the server's job — but the sandbox is where these ids are edited by hand, so it is where they drift.
    /// </summary>
    public sealed class StubDataTests
    {
        private SandboxSession _session;

        [SetUp]
        public void SetUp() => _session = SandboxSession.Create(Application.dataPath);

        /// <summary>Every SKU named by the catalog as unlocking a character or one of its outfits.</summary>
        private IEnumerable<string> UnlockingSkus() =>
            _session.Catalog.Characters.SelectMany(c => c.UnlockedBy.Concat(c.Outfits.SelectMany(o => o.UnlockedBy)));

        private bool IsSku(string id) => _session.Skus.TryGet(new Sku(id), out _);

        [Test]
        public void Every_sku_the_catalog_unlocks_with_exists()
        {
            var dangling = UnlockingSkus().Where(id => !IsSku(id)).Distinct().ToList();

            CollectionAssert.IsEmpty(dangling,
                "unlocked_by names SKUs the SKU catalog does not define: nothing could ever unlock those entries");
        }

        [Test]
        public void Every_bundle_grants_skus_that_exist()
        {
            var dangling = _session.Skus.All
                .Where(s => s.Kind == SkuKind.Bundle)
                .SelectMany(bundle => bundle.Contents.Select(c => c.Value))
                .Where(id => !IsSku(id))
                .Distinct()
                .ToList();

            CollectionAssert.IsEmpty(dangling, "a bundle promises SKUs that do not exist");
        }

        [Test]
        public void Everything_in_the_pull_pool_exists_as_a_sku()
        {
            // The odds for an account that holds nothing are the whole pool.
            var dangling = _session.Pulls.Odds(_ => false)
                .Select(o => o.Entry.ItemId)
                .Where(id => !IsSku(id))
                .Distinct()
                .ToList();

            CollectionAssert.IsEmpty(dangling, "the daily pull can win items that are not SKUs, so winning them grants nothing");
        }

        [Test]
        public void Everything_on_a_shelf_has_a_price()
        {
            var unpriced = _session.Store.Shelves().Values
                .SelectMany(items => items)
                .Where(item => item.Price == null)
                .Select(item => item.Sku.Value)
                .ToList();

            CollectionAssert.IsEmpty(unpriced, "on sale with no price: the sandbox price list and the SKU catalog have drifted apart");
        }

        [Test]
        public void A_character_or_outfit_sku_unlocks_something()
        {
            // Weather presets, pose packs and photo unlock are owned directly: ownership is checked against the SKU
            // itself. A character or outfit SKU means exactly one thing — it opens an entry in the catalog — so one that
            // opens nothing is sellable, priced, and grants the buyer nothing at all.
            var unlocking = new HashSet<string>(UnlockingSkus(), StringComparer.Ordinal);
            var grantNothing = _session.Skus.All
                .Where(s => s.Kind == SkuKind.Character || s.Kind == SkuKind.OutfitTexture || s.Kind == SkuKind.OutfitMesh)
                .Select(s => s.Sku.Value)
                .Where(id => !unlocking.Contains(id))
                .ToList();

            CollectionAssert.IsEmpty(grantNothing, "a character or outfit SKU that unlocks nothing in the catalog");
        }
    }
}
