using System;

namespace Holostudio.Avatar.Core
{
    /// <summary>
    /// Marker for capability-scoped behaviour, reached through <see cref="IAvatarInstance.TryGetFacet{TFacet}"/>.
    /// Every facet is governed by exactly one behavioral capability and vice versa (03 §3.2.4).
    /// </summary>
    public interface IAvatarFacet
    {
    }

    /// <summary>Names the capability that gates a facet or a derived output.</summary>
    [AttributeUsage(AttributeTargets.Interface | AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
    public sealed class GovernedByAttribute : Attribute
    {
        public GovernedByAttribute(string capabilityId)
        {
            CapabilityId = capabilityId;
        }

        public string CapabilityId { get; }
    }

    /// <summary>Skin tint for characters authored with a tint mask.</summary>
    [GovernedBy("material.skin_tint")]
    public interface IMaterialSkinTintFacet : IAvatarFacet
    {
        /// <summary>Tint amount in [0, 1]; values outside are clamped by the implementation.</summary>
        float Tint { get; set; }
    }
}
