using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core.Serialization;

namespace Holostudio.App.Commerce
{
    /// <summary>What an SKU is (07 §7.3). Prices are store configuration and are not modelled here.</summary>
    public enum SkuKind
    {
        Character,
        OutfitTexture,
        OutfitMesh,
        PosePack,
        WeatherPreset,
        PhotoUnlock,
        Bundle,
    }

    public sealed class SkuDefinition
    {
        public SkuDefinition(Sku sku, SkuKind kind, bool freeTier, IReadOnlyList<Sku> contents)
        {
            Sku = sku;
            Kind = kind;
            FreeTier = freeTier;
            Contents = contents ?? Array.Empty<Sku>();
            if (kind != SkuKind.Bundle && Contents.Count > 0) throw new ArgumentException("only bundles have contents", nameof(contents));
        }

        public Sku Sku { get; }
        public SkuKind Kind { get; }

        /// <summary>Owned by every account without a grant (07 §7.4).</summary>
        public bool FreeTier { get; }

        /// <summary>For a bundle: the SKUs it grants.</summary>
        public IReadOnlyList<Sku> Contents { get; }
    }

    public interface ISkuCatalog
    {
        bool TryGet(Sku sku, out SkuDefinition definition);
        IEnumerable<SkuDefinition> All { get; }
    }

    /// <summary>
    /// SKU catalog as data. Adding an SKU is a data change, like adding a character (02 §2.5). Format:
    /// <c>{"skus_version":1,"skus":[{"sku":"…","kind":"character","free_tier":false,"contents":[]}]}</c>.
    /// </summary>
    public sealed class JsonSkuCatalog : ISkuCatalog
    {
        public const int SupportedVersion = 1;

        private static readonly Dictionary<string, SkuKind> Kinds = new Dictionary<string, SkuKind>(StringComparer.Ordinal)
        {
            ["character"] = SkuKind.Character,
            ["outfit_texture"] = SkuKind.OutfitTexture,
            ["outfit_mesh"] = SkuKind.OutfitMesh,
            ["pose_pack"] = SkuKind.PosePack,
            ["weather_preset"] = SkuKind.WeatherPreset,
            ["photo_unlock"] = SkuKind.PhotoUnlock,
            ["bundle"] = SkuKind.Bundle,
        };

        private readonly Dictionary<Sku, SkuDefinition> _definitions;

        private JsonSkuCatalog(Dictionary<Sku, SkuDefinition> definitions)
        {
            _definitions = definitions;
        }

        public IEnumerable<SkuDefinition> All => _definitions.Values;

        public bool TryGet(Sku sku, out SkuDefinition definition) => _definitions.TryGetValue(sku, out definition);

        /// <summary>
        /// Parses a catalog. A document-level problem returns null with a reason. An invalid entry is skipped and listed
        /// in <paramref name="skipped"/>. A bundle naming an SKU the catalog does not define is invalid.
        /// </summary>
        public static JsonSkuCatalog Parse(string json, out string reason, List<string> skipped = null)
        {
            reason = null;
            if (json == null)
            {
                reason = "missing";
                return null;
            }

            if (!JsonScanner.TryScan(json, JsonLimits.Default, out var root, out var error))
            {
                reason = "malformed:" + error.Code;
                return null;
            }

            if (root.Kind != JsonKind.Object)
            {
                reason = "not_object";
                return null;
            }

            if (!JsonScanner.TryReadObject(json, root, true, out var members, out error))
            {
                reason = "malformed:" + error.Code;
                return null;
            }

            string version = null;
            JsonSpan? skus = null;
            foreach (var member in members)
            {
                if (member.Name == "skus_version" && member.Value.Kind == JsonKind.Number) version = member.Value.Slice(json);
                else if (member.Name == "skus" && member.Value.Kind == JsonKind.Array) skus = member.Value;
            }

            if (version != SupportedVersion.ToString())
            {
                reason = "version_unsupported";
                return null;
            }

            if (skus == null)
            {
                reason = "skus_missing";
                return null;
            }

            var definitions = new Dictionary<Sku, SkuDefinition>();
            foreach (var item in JsonScanner.ReadArray(json, skus.Value))
            {
                var definition = ReadEntry(json, item, out var entryError);
                if (definition == null || definitions.ContainsKey(definition.Sku))
                {
                    skipped?.Add(definition == null ? entryError : "duplicate:" + definition.Sku.Value);
                    continue;
                }

                definitions.Add(definition.Sku, definition);
            }

            var dangling = new List<Sku>();
            foreach (var definition in definitions.Values)
                foreach (var content in definition.Contents)
                    if (!definitions.ContainsKey(content)) { dangling.Add(definition.Sku); break; }

            foreach (var sku in dangling)
            {
                definitions.Remove(sku);
                skipped?.Add("bundle_unknown_content:" + sku.Value);
            }

            return new JsonSkuCatalog(definitions);
        }

        private static SkuDefinition ReadEntry(string json, JsonSpan span, out string error)
        {
            error = "not_object";
            if (span.Kind != JsonKind.Object || !JsonScanner.TryReadObject(json, span, true, out var members, out _)) return null;

            string sku = null, kind = null;
            var free = false;
            var contents = new List<Sku>();
            foreach (var member in members)
            {
                switch (member.Name)
                {
                    case "sku":
                        if (member.Value.Kind == JsonKind.String) sku = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case "kind":
                        if (member.Value.Kind == JsonKind.String) kind = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case "free_tier":
                        free = member.Value.Kind == JsonKind.True;
                        break;
                    case "contents":
                        if (member.Value.Kind != JsonKind.Array) { error = "contents_not_array"; return null; }
                        foreach (var content in JsonScanner.ReadArray(json, member.Value))
                        {
                            if (content.Kind != JsonKind.String) { error = "contents_item"; return null; }
                            contents.Add(new Sku(JsonScanner.DecodeString(json, content)));
                        }

                        break;
                }
            }

            if (string.IsNullOrEmpty(sku)) { error = "sku"; return null; }
            if (kind == null || !Kinds.TryGetValue(kind, out var parsedKind)) { error = "kind:" + sku; return null; }
            if (parsedKind != SkuKind.Bundle && contents.Count > 0) { error = "contents_on_non_bundle:" + sku; return null; }
            if (parsedKind == SkuKind.Bundle && contents.Count == 0) { error = "empty_bundle:" + sku; return null; }

            error = null;
            return new SkuDefinition(new Sku(sku), parsedKind, free, contents);
        }
    }
}
