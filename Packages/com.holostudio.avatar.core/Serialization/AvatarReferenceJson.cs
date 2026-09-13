using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Holostudio.Avatar.Core.Serialization
{
    public enum AvatarReferenceError
    {
        None = 0,
        MalformedJson,
        NotAnObject,
        DuplicateKey,
        MissingKey,
        WrongType,
        EmptyValue,
        BadVersion,
    }

    /// <summary>Result of <see cref="AvatarReferenceJson.Parse(string)"/>. Details name keys and positions, never values.</summary>
    public readonly struct AvatarReferenceParseResult
    {
        private AvatarReferenceParseResult(AvatarReference value, AvatarReferenceError error, string detail, JsonError jsonError)
        {
            Value = value;
            Error = error;
            Detail = detail;
            JsonError = jsonError;
        }

        public bool IsValid => Error == AvatarReferenceError.None;
        public AvatarReference Value { get; }
        public AvatarReferenceError Error { get; }
        public string Detail { get; }
        public JsonError JsonError { get; }

        internal static AvatarReferenceParseResult Valid(AvatarReference value) =>
            new AvatarReferenceParseResult(value, AvatarReferenceError.None, null, default);

        internal static AvatarReferenceParseResult Invalid(AvatarReferenceError error, string detail, JsonError jsonError = default) =>
            new AvatarReferenceParseResult(null, error, detail, jsonError);
    }

    /// <summary>Avatar reference wire format v1 (03 §3.3.1).</summary>
    public static class AvatarReferenceJson
    {
        private const string RefVersion = "ref_version";
        private const string Source = "source";
        private const string CharacterId = "character_id";
        private const string OutfitId = "outfit_id";
        private const string PoseId = "pose_id";
        private const string Parameters = "parameters";

        public static AvatarReferenceParseResult Parse(string json) => Parse(json, JsonLimits.Default);

        /// <summary>Never throws for any input string.</summary>
        public static AvatarReferenceParseResult Parse(string json, JsonLimits limits)
        {
            if (json == null) return AvatarReferenceParseResult.Invalid(AvatarReferenceError.MalformedJson, "input is null");
            if (limits == null) throw new ArgumentNullException(nameof(limits));

            if (!JsonScanner.TryScan(json, limits, out var root, out var jsonError))
                return AvatarReferenceParseResult.Invalid(AvatarReferenceError.MalformedJson, jsonError.ToString(), jsonError);
            if (root.Kind != JsonKind.Object)
                return AvatarReferenceParseResult.Invalid(AvatarReferenceError.NotAnObject, $"root is {root.Kind}");
            if (!JsonScanner.TryReadObject(json, root, true, out var members, out jsonError))
                return AvatarReferenceParseResult.Invalid(
                    jsonError.Code == JsonErrorCode.DuplicateKey ? AvatarReferenceError.DuplicateKey : AvatarReferenceError.MalformedJson,
                    jsonError.ToString(), jsonError);

            int? version = null;
            string source = null, character = null, outfit = null, pose = null;
            OpaqueJson? parameters = null;
            var unknown = new List<UnknownMember>();

            foreach (var member in members)
            {
                switch (member.Name)
                {
                    case RefVersion:
                        if (member.Value.Kind != JsonKind.Number) return WrongType(RefVersion);
                        if (!TryParseVersion(member.Value.Slice(json), out var parsedVersion))
                            return AvatarReferenceParseResult.Invalid(AvatarReferenceError.BadVersion, "ref_version must be an integer >= 1");
                        version = parsedVersion;
                        break;
                    case Source:
                        if (member.Value.Kind != JsonKind.String) return WrongType(Source);
                        source = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case CharacterId:
                        if (member.Value.Kind != JsonKind.String) return WrongType(CharacterId);
                        character = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case OutfitId:
                        if (member.Value.Kind != JsonKind.String) return WrongType(OutfitId);
                        outfit = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case PoseId:
                        if (member.Value.Kind != JsonKind.String) return WrongType(PoseId);
                        pose = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case Parameters:
                        parameters = new OpaqueJson(member.Value.Slice(json));
                        break;
                    default:
                        unknown.Add(new UnknownMember(member.RawName(json), member.Name, new OpaqueJson(member.Value.Slice(json))));
                        break;
                }
            }

            if (version == null) return Missing(RefVersion);
            if (source == null) return Missing(Source);
            if (character == null) return Missing(CharacterId);
            if (outfit == null) return Missing(OutfitId);
            if (pose == null) return Missing(PoseId);
            if (character.Length == 0) return Empty(CharacterId);
            if (outfit.Length == 0) return Empty(OutfitId);
            if (pose.Length == 0) return Empty(PoseId);

            return AvatarReferenceParseResult.Valid(new AvatarReference(version.Value, new AvatarSourceId(source),
                new CharacterId(character), new OutfitId(outfit), new PoseId(pose), parameters, unknown));
        }

        /// <summary>
        /// Writes the canonical form: known members in table order without whitespace, then unknown members in read
        /// order; opaque values and unknown names byte for byte. Throws if an opaque value is not a single valid JSON value.
        /// </summary>
        public static string Write(AvatarReference reference)
        {
            if (reference == null) throw new ArgumentNullException(nameof(reference));

            var builder = new StringBuilder(256);
            builder.Append("{\"").Append(RefVersion).Append("\":")
                .Append(reference.FormatVersion.ToString(CultureInfo.InvariantCulture));
            AppendStringMember(builder, Source, reference.Source.Value);
            AppendStringMember(builder, CharacterId, reference.Character.Value);
            AppendStringMember(builder, OutfitId, reference.Outfit.Value);
            AppendStringMember(builder, PoseId, reference.Pose.Value);

            if (reference.Parameters.HasValue)
            {
                RequireValidOpaque(reference.Parameters.Value, Parameters);
                builder.Append(",\"").Append(Parameters).Append("\":").Append(reference.Parameters.Value.Text);
            }

            foreach (var member in reference.UnknownMembers)
            {
                RequireValidOpaque(member.Value, member.Name);
                builder.Append(",\"").Append(member.RawName).Append("\":").Append(member.Value.Text);
            }

            return builder.Append('}').ToString();
        }

        private static void AppendStringMember(StringBuilder builder, string name, string value)
        {
            builder.Append(",\"").Append(name).Append("\":");
            JsonWriter.AppendString(builder, value);
        }

        private static void RequireValidOpaque(OpaqueJson value, string memberName)
        {
            if (!JsonScanner.TryScan(value.Text, JsonLimits.Default, out _, out var error))
                throw new ArgumentException($"member '{memberName}' is not a single valid JSON value ({error})");
        }

        private static bool TryParseVersion(string raw, out int version)
        {
            version = 0;
            if (raw.Length == 0 || raw.Length > 9) return false;
            foreach (var c in raw)
                if (c < '0' || c > '9') return false;
            version = int.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
            return version >= 1;
        }

        private static AvatarReferenceParseResult WrongType(string key) =>
            AvatarReferenceParseResult.Invalid(AvatarReferenceError.WrongType, key);

        private static AvatarReferenceParseResult Missing(string key) =>
            AvatarReferenceParseResult.Invalid(AvatarReferenceError.MissingKey, key);

        private static AvatarReferenceParseResult Empty(string key) =>
            AvatarReferenceParseResult.Invalid(AvatarReferenceError.EmptyValue, key);
    }
}
