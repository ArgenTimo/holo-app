using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Catalog;
using Holostudio.App.Commerce;

namespace Holostudio.App.Shell
{
    public enum CollectionItemKind
    {
        Character,
        Outfit,
    }

    /// <summary>
    /// One row of the collection screen (08 §8.4). Unowned items are shown as silhouettes with how to get them, which is
    /// what makes visible incompleteness the return driver.
    /// </summary>
    public sealed class CollectionItem
    {
        public CollectionItem(CollectionItemKind kind, string id, string characterId, bool owned, IReadOnlyList<Sku> unlockedBy)
        {
            Kind = kind;
            Id = id;
            CharacterId = characterId;
            Owned = owned;
            UnlockedBy = unlockedBy;
        }

        public CollectionItemKind Kind { get; }
        public string Id { get; }

        /// <summary>The character this row belongs to; equals <see cref="Id"/> for a character row.</summary>
        public string CharacterId { get; }

        public bool Owned { get; }

        /// <summary>Empty for a free item; otherwise every SKU that would unlock it (03 §3.9).</summary>
        public IReadOnlyList<Sku> UnlockedBy { get; }

        /// <summary>Unowned items are drawn as silhouettes (08 §8.4).</summary>
        public bool ShowAsSilhouette => !Owned;
    }

    /// <summary>
    /// Builds the collection from the catalog and entitlements. The catalog returns everything; ownership filtering
    /// happens here, at the shell (02 §2.3 rule 5). Entries the client is too old to render are left out.
    /// </summary>
    public static class CollectionModel
    {
        public static IReadOnlyList<CollectionItem> Build(CatalogManifest manifest, EntitlementService entitlements, AppVersion client)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            if (entitlements == null) throw new ArgumentNullException(nameof(entitlements));

            var items = new List<CollectionItem>();
            foreach (var character in manifest.Characters)
            {
                if (!character.IsAvailableFor(client)) continue;

                var characterSkus = Skus(character.UnlockedBy);
                items.Add(new CollectionItem(CollectionItemKind.Character, character.Id.Value, character.Id.Value,
                    entitlements.OwnsAny(characterSkus), characterSkus));

                foreach (var outfit in character.Outfits)
                {
                    var outfitSkus = Skus(outfit.UnlockedBy);

                    // An outfit is reachable only on a character the account has: it is owned when both are.
                    var owned = entitlements.OwnsAny(characterSkus) && entitlements.OwnsAny(outfitSkus);
                    items.Add(new CollectionItem(CollectionItemKind.Outfit, outfit.Id.Value, character.Id.Value, owned, outfitSkus));
                }
            }

            return items;
        }

        /// <summary>Characters the account can place right now, in catalog order.</summary>
        public static IReadOnlyList<string> OwnedCharacters(IReadOnlyList<CollectionItem> collection) =>
            collection.Where(i => i.Kind == CollectionItemKind.Character && i.Owned).Select(i => i.Id).ToList();

        private static IReadOnlyList<Sku> Skus(IReadOnlyList<string> ids)
        {
            var skus = new List<Sku>(ids.Count);
            foreach (var id in ids) skus.Add(new Sku(id));
            return skus;
        }
    }
}
