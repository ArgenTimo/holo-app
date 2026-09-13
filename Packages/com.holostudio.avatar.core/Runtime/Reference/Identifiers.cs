using System;

namespace Holostudio.Avatar.Core
{
    /// <summary>Avatar source identifier. Read only by shell construction (I1).</summary>
    public readonly struct AvatarSourceId : IEquatable<AvatarSourceId>
    {
        private readonly string _value;
        public AvatarSourceId(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(AvatarSourceId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is AvatarSourceId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public static bool operator ==(AvatarSourceId left, AvatarSourceId right) => left.Equals(right);
        public static bool operator !=(AvatarSourceId left, AvatarSourceId right) => !left.Equals(right);
        public override string ToString() => Value;
    }

    /// <summary>Catalog character identifier.</summary>
    public readonly struct CharacterId : IEquatable<CharacterId>
    {
        private readonly string _value;
        public CharacterId(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(CharacterId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is CharacterId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public static bool operator ==(CharacterId left, CharacterId right) => left.Equals(right);
        public static bool operator !=(CharacterId left, CharacterId right) => !left.Equals(right);
        public override string ToString() => Value;
    }

    /// <summary>Outfit identifier within a character.</summary>
    public readonly struct OutfitId : IEquatable<OutfitId>
    {
        private readonly string _value;
        public OutfitId(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(OutfitId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is OutfitId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public static bool operator ==(OutfitId left, OutfitId right) => left.Equals(right);
        public static bool operator !=(OutfitId left, OutfitId right) => !left.Equals(right);
        public override string ToString() => Value;
    }

    /// <summary>Pose identifier, resolved by the implementation — never a transform (02 §2.6).</summary>
    public readonly struct PoseId : IEquatable<PoseId>
    {
        private readonly string _value;
        public PoseId(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(PoseId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is PoseId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public static bool operator ==(PoseId left, PoseId right) => left.Equals(right);
        public static bool operator !=(PoseId left, PoseId right) => !left.Equals(right);
        public override string ToString() => Value;
    }

    /// <summary>
    /// Raw JSON text carried without interpretation. <c>avatar.core</c> never parses it (03 §3.3.1 rule 2).
    /// </summary>
    public readonly struct OpaqueJson : IEquatable<OpaqueJson>
    {
        private readonly string _text;
        public OpaqueJson(string text) { _text = text ?? throw new ArgumentNullException(nameof(text)); }
        public string Text => _text ?? string.Empty;
        public bool Equals(OpaqueJson other) => string.Equals(Text, other.Text, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is OpaqueJson other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text);
        public override string ToString() => Text;
    }

    /// <summary>A member the reader did not recognise, preserved exactly (03 §3.3.1 rule 2).</summary>
    public readonly struct UnknownMember
    {
        public UnknownMember(string rawName, string name, OpaqueJson value)
        {
            RawName = rawName ?? throw new ArgumentNullException(nameof(rawName));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Value = value;
        }

        /// <summary>The name as it appeared between the quotes, escapes included.</summary>
        public string RawName { get; }

        /// <summary>The decoded name.</summary>
        public string Name { get; }

        public OpaqueJson Value { get; }
    }
}
