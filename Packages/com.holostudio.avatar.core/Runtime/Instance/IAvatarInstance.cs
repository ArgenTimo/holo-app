using System;
using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.Avatar.Core
{
    /// <summary>What an instance is doing right now. Producers of the held glitch inputs (04 §4.3).</summary>
    [Flags]
    public enum AvatarActivity
    {
        None = 0,

        /// <summary>Building or rebuilding; feeds input <c>rebuild</c>. Outputs are not valid.</summary>
        Rebuilding = 1 << 0,

        /// <summary>Converging to a different outfit; feeds input <c>outfit_change</c>.</summary>
        ChangingOutfit = 1 << 1,
    }

    /// <summary>Why an instance cannot be shown. <see cref="None"/> while healthy.</summary>
    public enum AvatarFault
    {
        None = 0,

        /// <summary>Content could not be obtained (download, bundle, version mismatch). Degrade, never crash (02 §2.5).</summary>
        ContentUnavailable = 1,

        /// <summary>Content was obtained but the avatar could not be built.</summary>
        BuildFailed = 2,
    }

    /// <summary>Outcome of <see cref="IAvatarInstance.Apply"/>.</summary>
    public enum ApplyResult
    {
        /// <summary>The instance is converging; activity reports progress.</summary>
        Accepted = 0,

        /// <summary>The target equals the current reference.</summary>
        Unchanged = 1,

        /// <summary>Different source or character: the shell must resolve a new instance.</summary>
        RequiresNewInstance = 2,

        /// <summary>The target is not valid for this instance (unavailable outfit or pose, read-only reference).</summary>
        Rejected = 3,
    }

    /// <summary>
    /// A built avatar, from any source. Consumers never branch on its concrete type (I1); they query
    /// <see cref="Capabilities"/> and reach behaviour through facets (03 §3.3.3).
    /// </summary>
    public interface IAvatarInstance : IDisposable
    {
        /// <summary>The reference this instance currently represents.</summary>
        AvatarReference Reference { get; }

        ICapabilitySet Capabilities { get; }

        /// <summary>Feet at origin, facing +Z, metres.</summary>
        Transform Root { get; }

        AvatarActivity Activity { get; }

        AvatarFault Fault { get; }

        /// <summary>Raised on the main thread whenever <see cref="Activity"/>, <see cref="Fault"/> or <see cref="Reference"/> changes.</summary>
        event Action<IAvatarInstance> StateChanged;

        /// <summary>Valid while <see cref="Activity"/> does not contain <see cref="AvatarActivity.Rebuilding"/>.</summary>
        DerivedOutputs Outputs { get; }

        /// <summary>What the presentation layer needs to draw a frame, and nothing more.</summary>
        IReadOnlyList<IAvatarSurface> Surfaces { get; }

        /// <summary>
        /// Converge to another reference of the same source and character (outfit, pose, parameters). Never throws.
        /// </summary>
        ApplyResult Apply(AvatarReference target);

        /// <summary>True if and only if the facet's governing capability is declared (03 §3.2.4).</summary>
        bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet;
    }

    /// <summary>
    /// One drawable part of an avatar. A member belongs here only if the presentation layer cannot draw a frame
    /// without it; no render-pipeline types (03 §3.3.3).
    /// </summary>
    public interface IAvatarSurface
    {
        Renderer Renderer { get; }

        int SubmeshIndex { get; }

        /// <summary>The avatar's own material, restored in <c>solid</c> mode.</summary>
        Material SourceMaterial { get; }

        /// <summary>May change at any frame (texture variant).</summary>
        Texture Albedo { get; }

        /// <summary>Albedo UV scale (xy) and offset (zw). May change at any frame (texture blink).</summary>
        Vector4 AlbedoScaleOffset { get; }

        Color BaseColor { get; }
    }
}
