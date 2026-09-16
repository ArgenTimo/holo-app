using System.Collections.Generic;
using System.Globalization;
using Holostudio.Avatar.Core;
using Holostudio.Avatar.Core.Serialization;

namespace Holostudio.App.Catalog
{
    /// <summary>
    /// Reads a catalog manifest (03 §3.9) with the strict shared scanner. The manifest is untrusted network input:
    /// any failure of the document as a whole degrades to <see cref="CatalogStatus.ContentUnavailable"/>, an invalid
    /// entry is skipped with a diagnostic, and nothing throws.
    /// </summary>
    public static class CatalogManifestParser
    {
        public const int SupportedManifestVersion = 1;

        public static CatalogLoadResult Parse(string json, CatalogSession session)
        {
            if (session == null) throw new System.ArgumentNullException(nameof(session));
            if (json == null) return CatalogLoadResult.Unavailable("manifest_missing");

            if (!JsonScanner.TryScan(json, JsonLimits.Default, out var root, out var error))
                return CatalogLoadResult.Unavailable("manifest_malformed:" + error.Code);
            if (root.Kind != JsonKind.Object)
                return CatalogLoadResult.Unavailable("manifest_not_object");
            if (!JsonScanner.TryReadObject(json, root, true, out var members, out error))
                return CatalogLoadResult.Unavailable("manifest_malformed:" + error.Code);

            int? manifestVersion = null;
            string catalogVersion = null;
            JsonSpan? characters = null;
            foreach (var member in members)
            {
                switch (member.Name)
                {
                    case "manifest_version":
                        if (member.Value.Kind == JsonKind.Number && TryParseInt(member.Value.Slice(json), out var version))
                            manifestVersion = version;
                        break;
                    case "catalog_version":
                        if (member.Value.Kind == JsonKind.String) catalogVersion = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case "characters":
                        if (member.Value.Kind == JsonKind.Array) characters = member.Value;
                        break;
                }
            }

            if (manifestVersion == null) return CatalogLoadResult.Unavailable("manifest_version_missing");
            if (manifestVersion != SupportedManifestVersion) return CatalogLoadResult.Unavailable("manifest_version_unsupported");
            if (catalogVersion == null) return CatalogLoadResult.Unavailable("catalog_version_missing");
            if (characters == null) return CatalogLoadResult.Unavailable("characters_missing");

            var entries = new List<CatalogCharacter>();
            var seenIds = new HashSet<string>();
            var index = 0;
            foreach (var item in JsonScanner.ReadArray(json, characters.Value))
            {
                if (TryReadCharacter(json, item, session, out var character, out var reason))
                {
                    if (seenIds.Add(character.Id.Value)) entries.Add(character);
                    else session.Diagnostics.Warn("entry_duplicate_id", $"index {index}");
                }
                else
                {
                    session.Diagnostics.Warn("entry_invalid", $"index {index}: {reason}");
                }

                index++;
            }

            return CatalogLoadResult.Loaded(new CatalogManifest(manifestVersion.Value, catalogVersion, entries));
        }

        private static bool TryReadCharacter(string json, JsonSpan span, CatalogSession session, out CatalogCharacter character, out string reason)
        {
            character = null;
            if (span.Kind != JsonKind.Object) return Fail("not_object", out reason);
            if (!JsonScanner.TryReadObject(json, span, true, out var members, out var error)) return Fail("duplicate_key:" + error.Code, out reason);

            string id = null, minVersion = null, bundleRef = null, contentHash = null;
            JsonSpan? capabilities = null, outfits = null, poses = null, unlockedBy = null;
            foreach (var member in members)
            {
                switch (member.Name)
                {
                    case "character_id": id = StringOrNull(json, member.Value); break;
                    case "min_app_version": minVersion = StringOrNull(json, member.Value); break;
                    case "bundle_ref": bundleRef = StringOrNull(json, member.Value); break;
                    case "content_hash": contentHash = StringOrNull(json, member.Value); break;
                    case "capabilities": capabilities = ArrayOrNull(member.Value); break;
                    case "outfits": outfits = ArrayOrNull(member.Value); break;
                    case "available_poses": poses = ArrayOrNull(member.Value); break;
                    case "unlocked_by": unlockedBy = ArrayOrNull(member.Value); break;
                }
            }

            if (string.IsNullOrEmpty(id)) return Fail("character_id", out reason);
            if (minVersion == null || !AppVersion.TryParse(minVersion, out var minAppVersion)) return Fail("min_app_version", out reason);
            if (bundleRef == null) return Fail("bundle_ref", out reason);
            if (contentHash == null) return Fail("content_hash", out reason);
            if (capabilities == null) return Fail("capabilities", out reason);
            if (outfits == null) return Fail("outfits", out reason);
            if (poses == null) return Fail("available_poses", out reason);

            var declared = new List<Capability>();
            foreach (var item in JsonScanner.ReadArray(json, capabilities.Value))
            {
                if (item.Kind != JsonKind.String) return Fail("capabilities_item", out reason);
                var capabilityId = JsonScanner.DecodeString(json, item);
                if (!Capabilities.TryParse(capabilityId, out var capability)) session.ReportIgnoredCapability(capabilityId, reserved: false);
                else if (!capability.IsDeclarable) session.ReportIgnoredCapability(capabilityId, reserved: true);
                else declared.Add(capability);
            }

            var outfitList = new List<CatalogOutfit>();
            foreach (var item in JsonScanner.ReadArray(json, outfits.Value))
            {
                if (!TryReadOutfit(json, item, out var outfit)) return Fail("outfits_item", out reason);
                outfitList.Add(outfit);
            }

            if (outfitList.Count == 0) return Fail("outfits_empty", out reason);

            var poseList = new List<PoseId>();
            foreach (var item in JsonScanner.ReadArray(json, poses.Value))
            {
                var pose = StringOrNull(json, item);
                if (string.IsNullOrEmpty(pose)) return Fail("available_poses_item", out reason);
                poseList.Add(new PoseId(pose));
            }

            if (!TryReadSkuList(json, unlockedBy, out var unlockingSkus)) return Fail("unlocked_by", out reason);

            character = new CatalogCharacter(new CharacterId(id), new CapabilitySet(declared), minAppVersion, outfitList, poseList,
                bundleRef, contentHash, unlockingSkus);
            reason = null;
            return true;
        }

        /// <summary>An absent list is an empty list: the item is free (03 §3.9).</summary>
        private static bool TryReadSkuList(string json, JsonSpan? span, out List<string> skus)
        {
            skus = new List<string>();
            if (span == null) return true;
            foreach (var item in JsonScanner.ReadArray(json, span.Value))
            {
                var sku = StringOrNull(json, item);
                if (string.IsNullOrEmpty(sku)) return false;
                skus.Add(sku);
            }

            return true;
        }

        private static bool TryReadOutfit(string json, JsonSpan span, out CatalogOutfit outfit)
        {
            outfit = null;
            if (span.Kind != JsonKind.Object || !JsonScanner.TryReadObject(json, span, true, out var members, out _)) return false;

            string id = null, kind = null;
            JsonSpan? unlockedBy = null;
            foreach (var member in members)
            {
                if (member.Name == "outfit_id") id = StringOrNull(json, member.Value);
                else if (member.Name == "kind") kind = StringOrNull(json, member.Value);
                else if (member.Name == "unlocked_by") unlockedBy = ArrayOrNull(member.Value);
            }

            if (string.IsNullOrEmpty(id)) return false;
            OutfitKind parsedKind;
            if (kind == "texture") parsedKind = OutfitKind.Texture;
            else if (kind == "mesh") parsedKind = OutfitKind.Mesh;
            else return false;
            if (!TryReadSkuList(json, unlockedBy, out var unlockingSkus)) return false;

            outfit = new CatalogOutfit(new OutfitId(id), parsedKind, unlockingSkus);
            return true;
        }

        private static string StringOrNull(string json, JsonSpan span) =>
            span.Kind == JsonKind.String ? JsonScanner.DecodeString(json, span) : null;

        private static JsonSpan? ArrayOrNull(JsonSpan span) => span.Kind == JsonKind.Array ? span : (JsonSpan?)null;

        private static bool TryParseInt(string raw, out int value)
        {
            value = 0;
            if (raw.Length == 0 || raw.Length > 9) return false;
            foreach (var c in raw)
                if (c < '0' || c > '9') return false;
            value = int.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
            return true;
        }

        private static bool Fail(string code, out string reason)
        {
            reason = code;
            return false;
        }
    }
}
