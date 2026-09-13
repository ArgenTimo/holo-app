using System;
using System.Collections.Generic;

namespace Holostudio.Avatar.Core
{
    /// <summary>
    /// The capability registry (03 §3.2.3). One field per identifier and intentionally no public enumeration.
    /// Adding a field is a minor version; removing one is forbidden — mark it <see cref="ObsoleteAttribute"/>.
    /// </summary>
    public static class Capabilities
    {
        // Must precede the fields below: static initialisers run in textual order.
        private static readonly Dictionary<string, Capability> ById = new Dictionary<string, Capability>(StringComparer.Ordinal);

        public static readonly Capability GarmentBakedSets = Register("garment.baked_sets", CapabilityKind.Descriptive);
        public static readonly Capability FaceBlinkTexture = Register("face.blink_texture", CapabilityKind.Descriptive);
        public static readonly Capability PoseLibrary = Register("pose.library", CapabilityKind.Descriptive);
        public static readonly Capability MaterialSkinTint = Register("material.skin_tint", CapabilityKind.Behavioral);
        public static readonly Capability ClothSecondaryMotion = Register("cloth.secondary_motion", CapabilityKind.Descriptive);
        public static readonly Capability MeasureMetric = Register("measure.metric", CapabilityKind.Descriptive);

        // Reserved for the editor project (decision 0002).
        public static readonly Capability BodyEdit = Register("body.edit", CapabilityKind.Reserved);
        public static readonly Capability FaceEdit = Register("face.edit", CapabilityKind.Reserved);
        public static readonly Capability FaceExpressions = Register("face.expressions", CapabilityKind.Reserved);
        public static readonly Capability GarmentModular = Register("garment.modular", CapabilityKind.Reserved);
        public static readonly Capability HairSlot = Register("hair.slot", CapabilityKind.Reserved);
        public static readonly Capability PoseManual = Register("pose.manual", CapabilityKind.Reserved);
        public static readonly Capability InteractHand = Register("interact.hand", CapabilityKind.Reserved);

        /// <summary>
        /// Resolves an identifier read from data. Returns false for an identifier this client does not know.
        /// A reserved identifier parses; callers declaring capabilities must also check <see cref="Capability.IsDeclarable"/>.
        /// </summary>
        public static bool TryParse(string id, out Capability capability)
        {
            if (id != null && ById.TryGetValue(id, out capability)) return true;
            capability = default;
            return false;
        }

        /// <summary>Test-only view of the registry. Not public: consumers never iterate capabilities.</summary>
        internal static IEnumerable<Capability> Registered => ById.Values;

        private static Capability Register(string id, CapabilityKind kind)
        {
            var capability = new Capability(id, kind);
            ById.Add(id, capability);
            return capability;
        }
    }
}
