using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Holostudio.App.Analytics;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    /// <summary>
    /// Keeps the event model and the code that sends it from drifting apart (09 §9.1: the events ship in the first
    /// build). An event can be added to the schema and never sent, or a producer can send one nobody declared; both are
    /// invisible until someone reads a report that is empty for no reason.
    ///
    /// The check is syntactic — it looks for <c>AnalyticsSchema.Name</c> in the application sources — so it sees a
    /// producer that exists, not one that is reachable. That is still enough to catch the drift it exists for.
    /// </summary>
    public sealed class AnalyticsCoverageTests
    {
        /// <summary>
        /// Events with no producer yet, each waiting on something outside this repository. The test fails when one of
        /// them gains a producer, so the list is updated rather than quietly outliving its reason.
        /// </summary>
        private static readonly Dictionary<string, string> ExpectedGaps = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ar_tracking_lost"] = "AR layer, S3 (needs a device)",
            ["asset_download_failed"] = "catalog delivery over the network, S5",
            ["crash"] = "crash reporting SDK, S5 (external service)",
            ["store_opened"] = "store screen, S5 (no UI yet)",
            ["item_previewed"] = "store screen, S5 (no UI yet)",
            ["purchase_started"] = "billing, S5 (external service)",
            ["purchase_failed"] = "billing, S5 (external service)",
        };

        private static readonly string[] SourceRoots = { "Assets/App", "Packages" };

        private static IReadOnlyList<string> SchemaEvents() =>
            typeof(AnalyticsSchema)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(string))
                .Select(f => (string)f.GetValue(null))
                .ToList();

        /// <summary>Event names referenced as <c>AnalyticsSchema.Something</c> anywhere outside tests.</summary>
        private static HashSet<string> ProducedEvents()
        {
            var fieldsByName = typeof(AnalyticsSchema)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(string))
                .ToDictionary(f => f.Name, f => (string)f.GetValue(null), StringComparer.Ordinal);

            var produced = new HashSet<string>(StringComparer.Ordinal);
            foreach (var root in SourceRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                    if (file.Replace('\\', '/').Contains("/Tests/")) continue;
                    var text = File.ReadAllText(file);
                    foreach (var pair in fieldsByName)
                        if (text.Contains("AnalyticsSchema." + pair.Key)) produced.Add(pair.Value);
                }
            }

            return produced;
        }

        [Test]
        public void Every_declared_event_has_a_producer_or_a_recorded_reason()
        {
            var missing = SchemaEvents().Where(e => !ProducedEvents().Contains(e) && !ExpectedGaps.ContainsKey(e)).ToList();

            CollectionAssert.IsEmpty(missing,
                "declared in AnalyticsSchema but nothing sends them; add a producer or record why not in ExpectedGaps");
        }

        [Test]
        public void Recorded_gaps_are_still_gaps()
        {
            var produced = ProducedEvents();
            var closed = ExpectedGaps.Keys.Where(produced.Contains).ToList();

            CollectionAssert.IsEmpty(closed, "these events now have producers: remove them from ExpectedGaps");
        }

        [Test]
        public void Recorded_gaps_name_real_events()
        {
            var events = SchemaEvents();
            var unknown = ExpectedGaps.Keys.Where(e => !events.Contains(e)).ToList();

            CollectionAssert.IsEmpty(unknown, "ExpectedGaps names events the schema does not declare");
        }

        [Test]
        public void The_funnel_report_events_all_have_producers()
        {
            // 09 §9.2: install → first placement → first photo → store open → purchase is the report H3 rests on.
            var produced = ProducedEvents();
            foreach (var name in new[]
                     {
                         AnalyticsSchema.AppOpen, AnalyticsSchema.FirstPlacement, AnalyticsSchema.FirstPhoto,
                         AnalyticsSchema.PurchaseCompleted, AnalyticsSchema.SessionStart, AnalyticsSchema.SessionEnd,
                         AnalyticsSchema.FpsSample, AnalyticsSchema.ThermalState,
                     })
                Assert.Contains(name, produced.ToList(), $"'{name}' has no producer");
        }
    }
}
