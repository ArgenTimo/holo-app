using System;
using System.Linq;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// The baked avatar source. Refuses content that declares a capability this implementation cannot honour fully —
    /// a declared capability works or the character is unavailable, never half-working (00 rule 2).
    /// </summary>
    public sealed class BakedAvatarSource : IAvatarSource
    {
        public static readonly AvatarSourceId SourceId = new AvatarSourceId("baked");

        private readonly IBakedContentProvider _provider;
        private readonly Action<string> _diagnostics;

        public BakedAvatarSource(IBakedContentProvider provider, Action<string> diagnostics = null)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _diagnostics = diagnostics ?? (message => Debug.LogWarning("[baked] " + message));
        }

        public AvatarSourceId Id => SourceId;

        public ResolveResult Resolve(AvatarReference reference) =>
            TryBuild(reference, out var instance, out var status) ? ResolveResult.Resolved(instance) : ResolveResult.Failed(status);

        /// <summary>
        /// Resolution with the concrete instance, for this package's own tests and tools; consumers use
        /// <see cref="Resolve"/> and see only <see cref="IAvatarInstance"/>.
        /// </summary>
        internal bool TryBuild(AvatarReference reference, out BakedAvatarInstance instance, out ResolveStatus status)
        {
            instance = null;
            status = Check(reference, out var content);
            if (status != ResolveStatus.Resolved) return false;

            try
            {
                instance = new BakedAvatarInstance(content, reference);
                return true;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                _diagnostics($"{reference.Character.Value}: build failed: {e.Message}");
                status = ResolveStatus.ContentUnavailable;
                return false;
            }
        }

        private ResolveStatus Check(AvatarReference reference, out BakedCharacterContent content)
        {
            content = null;
            if (reference == null) return ResolveStatus.ContentUnavailable;
            if (reference.Source != Id) return ResolveStatus.SourceMismatch;
            if (!_provider.TryGet(reference.Character, out content)) return ResolveStatus.UnknownCharacter;

            var problem = ExplainUnsupported(content);
            if (problem != null)
            {
                _diagnostics($"{reference.Character.Value}: {problem}");
                return ResolveStatus.ContentUnavailable;
            }

            if (!content.CatalogOutfits.Contains(reference.Outfit)) return ResolveStatus.UnknownOutfit;
            if (!AcceptsPose(content, reference.Pose)) return ResolveStatus.PoseRejected;
            return ResolveStatus.Resolved;
        }

        internal static bool AcceptsPose(BakedCharacterContent content, PoseId pose)
        {
            if (!content.Capabilities.Has(Capabilities.PoseLibrary)) return pose.Value == content.Definition.defaultPoseId;
            return content.AvailablePoses.Contains(pose) && content.PoseLibrary != null && content.PoseLibrary.TryGet(pose.Value, out _);
        }

        /// <summary>Null when the content can be built with every declared capability working; otherwise why not.</summary>
        internal static string ExplainUnsupported(BakedCharacterContent content)
        {
            var definition = content.Definition;
            var capabilities = content.Capabilities;

            // Capabilities a baked avatar never declares (03 §3.2).
            if (capabilities.Has(Capabilities.MaterialSkinTint)) return "material.skin_tint is not implemented for baked avatars";
            if (capabilities.Has(Capabilities.ClothSecondaryMotion)) return "cloth.secondary_motion is not supported by baked avatars";
            if (capabilities.Has(Capabilities.MeasureMetric)) return "measure.metric is not supported by baked avatars";

            if (definition.prefab == null) return "definition has no prefab";
            var animator = definition.prefab.GetComponentInChildren<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return "prefab has no Humanoid avatar";

            if (content.CatalogOutfits.Count == 0) return "catalog declares no outfits";
            foreach (var outfit in content.CatalogOutfits)
            {
                var baked = definition.FindOutfit(outfit.Value);
                if (baked == null) return $"catalog outfit '{outfit.Value}' is missing from the definition";
                if (baked.kind == BakedOutfitKind.Mesh && baked.meshVariant == null) return $"mesh outfit '{outfit.Value}' has no mesh";
            }

            if (capabilities.Has(Capabilities.GarmentBakedSets) != (content.CatalogOutfits.Count > 1 || definition.outfits.Count > 1))
            {
                if (!capabilities.Has(Capabilities.GarmentBakedSets)) return "several outfits exist but garment.baked_sets is not declared";
            }

            if (capabilities.Has(Capabilities.FaceBlinkTexture) && (!definition.blink.authored || definition.blink.eyeAlbedo == null))
                return "face.blink_texture declared but no blink region is authored";

            if (capabilities.Has(Capabilities.PoseLibrary))
            {
                if (content.PoseLibrary == null) return "pose.library declared but no pose library supplied";
                foreach (var pose in content.AvailablePoses)
                    if (!content.PoseLibrary.TryGet(pose.Value, out _)) return $"available pose '{pose.Value}' is not in the library";
            }
            else if (string.IsNullOrEmpty(definition.defaultPoseId))
            {
                return "no pose.library and no default pose";
            }

            return null;
        }
    }
}
