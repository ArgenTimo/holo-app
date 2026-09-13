using System;

namespace Holostudio.Avatar.Core
{
    /// <summary>
    /// Kind of a capability, declared in the registry (03 §3.2.3).
    /// </summary>
    public enum CapabilityKind
    {
        /// <summary>Reserved for the editor project; cannot be declared until a kind is assigned.</summary>
        Reserved = 0,

        /// <summary>The consumer learns a fact and adapts. Never has a facet.</summary>
        Descriptive = 1,

        /// <summary>The consumer invokes something. Has exactly one facet.</summary>
        Behavioral = 2,
    }

    /// <summary>
    /// A capability identifier. Deliberately a struct wrapping a string, not an enum: <c>case</c> labels require
    /// constants, so exhaustive matching does not compile naturally. Capabilities are queried with
    /// <see cref="ICapabilitySet.Has"/>, never matched (03 §3.2.1).
    /// </summary>
    public readonly struct Capability : IEquatable<Capability>
    {
        private readonly string _id;

        internal Capability(string id, CapabilityKind kind)
        {
            _id = id;
            Kind = kind;
        }

        /// <summary>Dotted identifier, e.g. <c>material.skin_tint</c>.</summary>
        public string Id => _id ?? string.Empty;

        public CapabilityKind Kind { get; }

        /// <summary>False for <see cref="CapabilityKind.Reserved"/>: no avatar or catalog entry may declare it.</summary>
        public bool IsDeclarable => Kind != CapabilityKind.Reserved;

        public bool Equals(Capability other) => string.Equals(Id, other.Id, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is Capability other && Equals(other);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);

        public static bool operator ==(Capability left, Capability right) => left.Equals(right);

        public static bool operator !=(Capability left, Capability right) => !left.Equals(right);

        public override string ToString() => Id;
    }
}
