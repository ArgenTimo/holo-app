using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Catalog;
using Holostudio.Avatar.Baked;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Development and bundled-character registry of baked definitions by character id. Bundle download replaces it in
    /// S5 delivery behind the same provider.
    /// </summary>
    [CreateAssetMenu(menuName = "Holostudio/Baked Definition Registry", fileName = "BakedDefinitionRegistry")]
    public sealed class BakedDefinitionRegistry : ScriptableObject
    {
        public List<BakedCharacterDefinition> definitions = new List<BakedCharacterDefinition>();
        public BakedPoseLibrary poseLibrary;

        public bool TryGet(CharacterId character, out BakedCharacterDefinition definition)
        {
            definition = definitions.Find(d => d != null && d.characterId == character.Value);
            return definition != null;
        }
    }

    /// <summary>
    /// Joins what the catalog declares (capabilities, outfits, poses, minimum client) with the baked definition that
    /// renders it. The avatar.baked package never references the catalog; this is where the two meet (02 §2.3).
    /// </summary>
    public sealed class CatalogBakedContentProvider : IBakedContentProvider
    {
        private readonly CatalogManifest _manifest;
        private readonly BakedDefinitionRegistry _registry;
        private readonly AppVersion _client;

        public CatalogBakedContentProvider(CatalogManifest manifest, BakedDefinitionRegistry registry, AppVersion client)
        {
            _manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
            _registry = registry != null ? registry : throw new ArgumentNullException(nameof(registry));
            _client = client;
        }

        public bool TryGet(CharacterId character, out BakedCharacterContent content)
        {
            content = null;
            var entry = _manifest.Characters.FirstOrDefault(c => c.Id == character);
            if (entry == null || !entry.IsAvailableFor(_client)) return false;
            if (!_registry.TryGet(character, out var definition)) return false;

            content = new BakedCharacterContent(
                definition,
                entry.Capabilities,
                entry.Outfits.Select(o => o.Id).ToList(),
                entry.AvailablePoses,
                _registry.poseLibrary);
            return true;
        }
    }
}
