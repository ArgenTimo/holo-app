using System;
using System.Collections.Generic;
using System.Globalization;
using Holostudio.Avatar.Core.Serialization;

namespace Holostudio.App.Engagement
{
    /// <summary>Kinds allowed in the daily pull pool: cheap items only (08 §8.5).</summary>
    public enum PullItemKind
    {
        Pose,
        WeatherPreset,
        OutfitTexture,
    }

    public sealed class PullPoolEntry
    {
        public PullPoolEntry(string itemId, PullItemKind kind, string rarity, double weight)
        {
            if (string.IsNullOrEmpty(itemId)) throw new ArgumentException("item id is required", nameof(itemId));
            if (!(weight > 0) || double.IsInfinity(weight)) throw new ArgumentOutOfRangeException(nameof(weight), "weight must be positive");
            ItemId = itemId;
            Kind = kind;
            Rarity = rarity ?? string.Empty;
            Weight = weight;
        }

        /// <summary>The item granted; the shell maps it to an SKU and grants it through commerce.</summary>
        public string ItemId { get; }

        public PullItemKind Kind { get; }
        public string Rarity { get; }
        public double Weight { get; }
    }

    /// <summary>
    /// The pull pool as data. Characters and mesh variants are rejected by construction: they are not a
    /// <see cref="PullItemKind"/>, and an entry naming them is skipped with a reason (08 §8.5).
    /// Format: <c>{"pool_version":1,"entries":[{"item":"…","kind":"weather_preset","rarity":"rare","weight":10}]}</c>.
    /// </summary>
    public sealed class PullPool
    {
        public const int SupportedVersion = 1;

        private static readonly Dictionary<string, PullItemKind> Kinds = new Dictionary<string, PullItemKind>(StringComparer.Ordinal)
        {
            ["pose"] = PullItemKind.Pose,
            ["weather_preset"] = PullItemKind.WeatherPreset,
            ["outfit_texture"] = PullItemKind.OutfitTexture,
        };

        public PullPool(IReadOnlyList<PullPoolEntry> entries)
        {
            Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        }

        public IReadOnlyList<PullPoolEntry> Entries { get; }

        public static PullPool Parse(string json, out string reason, List<string> skipped = null)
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
            JsonSpan? entries = null;
            foreach (var member in members)
            {
                if (member.Name == "pool_version" && member.Value.Kind == JsonKind.Number) version = member.Value.Slice(json);
                else if (member.Name == "entries" && member.Value.Kind == JsonKind.Array) entries = member.Value;
            }

            if (version != SupportedVersion.ToString(CultureInfo.InvariantCulture))
            {
                reason = "version_unsupported";
                return null;
            }

            if (entries == null)
            {
                reason = "entries_missing";
                return null;
            }

            var list = new List<PullPoolEntry>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in JsonScanner.ReadArray(json, entries.Value))
            {
                var entry = ReadEntry(json, item, out var entryError);
                if (entry == null) { skipped?.Add(entryError); continue; }
                if (!ids.Add(entry.ItemId)) { skipped?.Add("duplicate:" + entry.ItemId); continue; }
                list.Add(entry);
            }

            return new PullPool(list);
        }

        private static PullPoolEntry ReadEntry(string json, JsonSpan span, out string error)
        {
            error = "not_object";
            if (span.Kind != JsonKind.Object || !JsonScanner.TryReadObject(json, span, true, out var members, out _)) return null;

            string item = null, kind = null, rarity = null;
            double weight = 0;
            foreach (var member in members)
            {
                switch (member.Name)
                {
                    case "item":
                        if (member.Value.Kind == JsonKind.String) item = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case "kind":
                        if (member.Value.Kind == JsonKind.String) kind = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case "rarity":
                        if (member.Value.Kind == JsonKind.String) rarity = JsonScanner.DecodeString(json, member.Value);
                        break;
                    case "weight":
                        if (member.Value.Kind == JsonKind.Number)
                            double.TryParse(member.Value.Slice(json), NumberStyles.Float, CultureInfo.InvariantCulture, out weight);
                        break;
                }
            }

            if (string.IsNullOrEmpty(item)) { error = "item"; return null; }
            if (kind == null || !Kinds.TryGetValue(kind, out var parsedKind)) { error = "kind_not_allowed:" + item; return null; }
            if (!(weight > 0) || double.IsInfinity(weight)) { error = "weight:" + item; return null; }

            error = null;
            return new PullPoolEntry(item, parsedKind, rarity, weight);
        }
    }
}
