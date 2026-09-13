using System;
using System.Collections.Generic;

namespace Holostudio.Avatar.Core
{
    /// <summary>
    /// The part of the character record owned by <c>avatar.core</c> (02 §2.7, 03 §3.3.1). Immutable.
    /// </summary>
    public sealed class AvatarReference
    {
        /// <summary>The wire format version this client writes and fully understands.</summary>
        public const int CurrentFormatVersion = 1;

        private static readonly HashSet<string> KnownMemberNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "ref_version", "source", "character_id", "outfit_id", "pose_id", "parameters",
        };

        private readonly UnknownMember[] _unknownMembers;

        /// <summary>Full constructor for serialisers. Throws on values no valid document can produce.</summary>
        public AvatarReference(int formatVersion, AvatarSourceId source, CharacterId character, OutfitId outfit,
            PoseId pose, OpaqueJson? parameters, IReadOnlyList<UnknownMember> unknownMembers)
        {
            if (formatVersion < 1) throw new ArgumentOutOfRangeException(nameof(formatVersion), "must be >= 1");
            if (character.Value.Length == 0) throw new ArgumentException("character must not be empty", nameof(character));
            if (outfit.Value.Length == 0) throw new ArgumentException("outfit must not be empty", nameof(outfit));
            if (pose.Value.Length == 0) throw new ArgumentException("pose must not be empty", nameof(pose));

            _unknownMembers = unknownMembers == null ? Array.Empty<UnknownMember>() : new UnknownMember[unknownMembers.Count];
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < _unknownMembers.Length; i++)
            {
                var member = unknownMembers[i];
                if (member.RawName == null)
                    throw new ArgumentException("unknown member is uninitialised", nameof(unknownMembers));
                if (KnownMemberNames.Contains(member.Name) || !names.Add(member.Name))
                    throw new ArgumentException($"unknown member '{member.Name}' duplicates another member", nameof(unknownMembers));
                _unknownMembers[i] = member;
            }

            FormatVersion = formatVersion;
            Source = source;
            Character = character;
            Outfit = outfit;
            Pose = pose;
            Parameters = parameters;
        }

        /// <summary>A new reference in the current format with no parameters and no unknown members.</summary>
        public static AvatarReference Create(AvatarSourceId source, CharacterId character, OutfitId outfit, PoseId pose) =>
            new AvatarReference(CurrentFormatVersion, source, character, outfit, pose, null, null);

        /// <summary><c>ref_version</c> as read.</summary>
        public int FormatVersion { get; }

        /// <summary>True when written by a newer client: preserved on write, never modified (03 §3.3.1 rule 3).</summary>
        public bool IsReadOnly => FormatVersion > CurrentFormatVersion;

        public AvatarSourceId Source { get; }
        public CharacterId Character { get; }
        public OutfitId Outfit { get; }
        public PoseId Pose { get; }

        /// <summary>Opaque parameter payload; null when the member is absent. Unused in pre-MVP.</summary>
        public OpaqueJson? Parameters { get; }

        /// <summary>Unknown members in the order they were read.</summary>
        public IReadOnlyList<UnknownMember> UnknownMembers => _unknownMembers;

        public bool TryWithOutfit(OutfitId outfit, out AvatarReference result) =>
            TryCopy(outfit, Pose, Parameters, out result);

        public bool TryWithPose(PoseId pose, out AvatarReference result) =>
            TryCopy(Outfit, pose, Parameters, out result);

        public bool TryWithParameters(OpaqueJson? parameters, out AvatarReference result) =>
            TryCopy(Outfit, Pose, parameters, out result);

        private bool TryCopy(OutfitId outfit, PoseId pose, OpaqueJson? parameters, out AvatarReference result)
        {
            if (IsReadOnly || outfit.Value.Length == 0 || pose.Value.Length == 0)
            {
                result = null;
                return false;
            }

            result = new AvatarReference(FormatVersion, Source, Character, outfit, pose, parameters, _unknownMembers);
            return true;
        }
    }
}
