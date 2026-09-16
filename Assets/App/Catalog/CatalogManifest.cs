using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;

namespace Holostudio.App.Catalog
{
    /// <summary>How an outfit variant is realised (03 §3.4).</summary>
    public enum OutfitKind
    {
        Texture = 0,
        Mesh = 1,
    }

    public sealed class CatalogOutfit
    {
        public CatalogOutfit(OutfitId id, OutfitKind kind, IReadOnlyList<string> unlockedBy)
        {
            Id = id;
            Kind = kind;
            UnlockedBy = unlockedBy ?? Array.Empty<string>();
        }

        public OutfitId Id { get; }
        public OutfitKind Kind { get; }

        /// <summary>SKUs that unlock this outfit; empty means free (03 §3.9).</summary>
        public IReadOnlyList<string> UnlockedBy { get; }
    }

    /// <summary>One character entry (03 §3.9). The catalog returns every entry regardless of ownership.</summary>
    public sealed class CatalogCharacter
    {
        public CatalogCharacter(CharacterId id, ICapabilitySet capabilities, AppVersion minAppVersion,
            IReadOnlyList<CatalogOutfit> outfits, IReadOnlyList<PoseId> availablePoses, string bundleRef, string contentHash,
            IReadOnlyList<string> unlockedBy)
        {
            UnlockedBy = unlockedBy ?? Array.Empty<string>();
            Id = id;
            Capabilities = capabilities ?? throw new ArgumentNullException(nameof(capabilities));
            MinAppVersion = minAppVersion;
            Outfits = outfits ?? throw new ArgumentNullException(nameof(outfits));
            AvailablePoses = availablePoses ?? throw new ArgumentNullException(nameof(availablePoses));
            BundleRef = bundleRef ?? throw new ArgumentNullException(nameof(bundleRef));
            ContentHash = contentHash ?? throw new ArgumentNullException(nameof(contentHash));
        }

        public CharacterId Id { get; }

        /// <summary>Declared capabilities: the source of truth for what the character can do (03 §3.2).</summary>
        public ICapabilitySet Capabilities { get; }

        public AppVersion MinAppVersion { get; }
        public IReadOnlyList<CatalogOutfit> Outfits { get; }
        public IReadOnlyList<PoseId> AvailablePoses { get; }

        /// <summary>Opaque bundle location; delivery is specified in S5.</summary>
        public string BundleRef { get; }

        /// <summary>Opaque until the hash algorithm is decided (03 §3.9).</summary>
        public string ContentHash { get; }

        /// <summary>
        /// SKUs that unlock this character — any one of them is enough, and an empty list means free (03 §3.9).
        /// Several SKUs unlocking the same item is the normal case: the item's own SKU and a bundle.
        /// </summary>
        public IReadOnlyList<string> UnlockedBy { get; }

        /// <summary>An older client shows the entry as unavailable and never loads it.</summary>
        public bool IsAvailableFor(AppVersion client) => client >= MinAppVersion;
    }

    public sealed class CatalogManifest
    {
        public CatalogManifest(int manifestVersion, string catalogVersion, IReadOnlyList<CatalogCharacter> characters)
        {
            ManifestVersion = manifestVersion;
            CatalogVersion = catalogVersion ?? throw new ArgumentNullException(nameof(catalogVersion));
            Characters = characters ?? throw new ArgumentNullException(nameof(characters));
        }

        public int ManifestVersion { get; }

        /// <summary>Content revision; recorded on every analytics event (09 §9.3).</summary>
        public string CatalogVersion { get; }

        public IReadOnlyList<CatalogCharacter> Characters { get; }
    }

    public enum CatalogStatus
    {
        Loaded = 0,

        /// <summary>The manifest cannot be used. The application shows "content unavailable" (02 §2.5).</summary>
        ContentUnavailable = 1,
    }

    public readonly struct CatalogLoadResult
    {
        private CatalogLoadResult(CatalogStatus status, CatalogManifest manifest, string reason)
        {
            Status = status;
            Manifest = manifest;
            Reason = reason;
        }

        public CatalogStatus Status { get; }
        public CatalogManifest Manifest { get; }

        /// <summary>Diagnostic code for an unavailable catalog; never contains manifest content.</summary>
        public string Reason { get; }

        public static CatalogLoadResult Loaded(CatalogManifest manifest) =>
            new CatalogLoadResult(CatalogStatus.Loaded, manifest ?? throw new ArgumentNullException(nameof(manifest)), null);

        public static CatalogLoadResult Unavailable(string reason) =>
            new CatalogLoadResult(CatalogStatus.ContentUnavailable, null, reason);
    }

    /// <summary>Where a manifest comes from. Local JSON now; remote delivery in S5.</summary>
    public interface ICatalogSource
    {
        CatalogLoadResult Load();
    }
}
