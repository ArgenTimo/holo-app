using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// What the baked source needs for one character: the definition from its bundle plus the facts its catalog entry
    /// declares. The shell assembles it; avatar.baked never references the catalog (02 §2.3).
    /// </summary>
    public sealed class BakedCharacterContent
    {
        public BakedCharacterContent(BakedCharacterDefinition definition, ICapabilitySet capabilities,
            IReadOnlyList<OutfitId> catalogOutfits, IReadOnlyList<PoseId> availablePoses, BakedPoseLibrary poseLibrary)
        {
            Definition = definition != null ? definition : throw new ArgumentNullException(nameof(definition));
            Capabilities = capabilities ?? throw new ArgumentNullException(nameof(capabilities));
            CatalogOutfits = catalogOutfits ?? throw new ArgumentNullException(nameof(catalogOutfits));
            AvailablePoses = availablePoses ?? throw new ArgumentNullException(nameof(availablePoses));
            PoseLibrary = poseLibrary;
        }

        public BakedCharacterDefinition Definition { get; }
        public ICapabilitySet Capabilities { get; }
        public IReadOnlyList<OutfitId> CatalogOutfits { get; }
        public IReadOnlyList<PoseId> AvailablePoses { get; }
        public BakedPoseLibrary PoseLibrary { get; }
    }

    /// <summary>Supplies content by character id. Synchronous for now; bundle download arrives with S5 delivery.</summary>
    public interface IBakedContentProvider
    {
        bool TryGet(CharacterId character, out BakedCharacterContent content);
    }
}
