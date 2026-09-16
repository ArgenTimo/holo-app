using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Holostudio.Avatar.Core;
using NUnit.Framework;

namespace Holostudio.App.Catalog.Tests
{
    // 03 §3.9 catalog entry, §3.2.6 unknown capabilities, 02 §2.5 degrade never crash, T-CAT-1 seed.
    public sealed class CatalogManifestParserTests
    {
        private sealed class RecordingDiagnostics : ICatalogDiagnostics
        {
            public readonly List<(string Code, string Detail)> Warnings = new List<(string, string)>();
            public void Warn(string code, string detail) => Warnings.Add((code, detail));
        }

        private RecordingDiagnostics _diagnostics;
        private CatalogSession _session;

        [SetUp]
        public void SetUp()
        {
            _diagnostics = new RecordingDiagnostics();
            _session = new CatalogSession(_diagnostics);
        }

        private static string Entry(string id, string capabilities = "\"pose.library\"", string minVersion = "0.1.0",
            string outfits = "{\"outfit_id\":\"o1\",\"kind\":\"texture\"}", string extra = "") =>
            "{\"character_id\":\"" + id + "\",\"capabilities\":[" + capabilities + "],\"min_app_version\":\"" + minVersion +
            "\",\"outfits\":[" + outfits + "],\"available_poses\":[\"p1\",\"p2\"],\"bundle_ref\":\"b\",\"content_hash\":\"h\"" + extra + "}";

        private static string Manifest(params string[] entries) =>
            "{\"manifest_version\":1,\"catalog_version\":\"c7\",\"characters\":[" + string.Join(",", entries) + "]}";

        private CatalogManifest LoadValid(string json)
        {
            var result = CatalogManifestParser.Parse(json, _session);
            Assert.AreEqual(CatalogStatus.Loaded, result.Status, result.Reason);
            return result.Manifest;
        }

        [Test]
        public void Reads_every_documented_field()
        {
            var manifest = LoadValid(Manifest(Entry("hc_012", "\"garment.baked_sets\",\"pose.library\"", "1.2.3",
                "{\"outfit_id\":\"casual\",\"kind\":\"texture\"},{\"outfit_id\":\"dress\",\"kind\":\"mesh\"}")));

            Assert.AreEqual(1, manifest.ManifestVersion);
            Assert.AreEqual("c7", manifest.CatalogVersion);
            var character = manifest.Characters.Single();
            Assert.AreEqual("hc_012", character.Id.Value);
            Assert.IsTrue(character.Capabilities.Has(Capabilities.GarmentBakedSets));
            Assert.IsTrue(character.Capabilities.Has(Capabilities.PoseLibrary));
            Assert.IsFalse(character.Capabilities.Has(Capabilities.MaterialSkinTint));
            Assert.AreEqual(new AppVersion(1, 2, 3), character.MinAppVersion);
            CollectionAssert.AreEqual(new[] { OutfitKind.Texture, OutfitKind.Mesh }, character.Outfits.Select(o => o.Kind));
            CollectionAssert.AreEqual(new[] { "p1", "p2" }, character.AvailablePoses.Select(p => p.Value));
            Assert.AreEqual("b", character.BundleRef);
            Assert.AreEqual("h", character.ContentHash);
            CollectionAssert.IsEmpty(_diagnostics.Warnings);
        }

        [Test]
        public void Unknown_capability_is_ignored_logged_once_per_id_and_does_not_reject_the_entry()
        {
            var manifest = LoadValid(Manifest(
                Entry("a", "\"pose.library\",\"hologram.v2_sparkles\""),
                Entry("b", "\"hologram.v2_sparkles\",\"garment.baked_sets\"")));

            Assert.AreEqual(2, manifest.Characters.Count);
            Assert.IsTrue(manifest.Characters[0].Capabilities.Has(Capabilities.PoseLibrary));
            Assert.IsTrue(manifest.Characters[1].Capabilities.Has(Capabilities.GarmentBakedSets));
            Assert.AreEqual(1, _diagnostics.Warnings.Count(w => w.Code == "capability_unknown"));

            // Same session, next load: still reported only once.
            LoadValid(Manifest(Entry("c", "\"hologram.v2_sparkles\"")));
            Assert.AreEqual(1, _diagnostics.Warnings.Count(w => w.Code == "capability_unknown"));
        }

        [Test]
        public void Reserved_capability_is_treated_like_an_unknown_one()
        {
            var manifest = LoadValid(Manifest(Entry("a", "\"body.edit\",\"pose.library\"")));

            Assert.IsFalse(manifest.Characters[0].Capabilities.Has(Capabilities.BodyEdit));
            Assert.IsTrue(manifest.Characters[0].Capabilities.Has(Capabilities.PoseLibrary));
            Assert.AreEqual(1, _diagnostics.Warnings.Count(w => w.Code == "capability_reserved"));
        }

        [Test]
        public void Unlocking_skus_are_read_for_characters_and_outfits()
        {
            var manifest = LoadValid(Manifest(Entry("hc_paid",
                outfits: "{\"outfit_id\":\"free_look\",\"kind\":\"texture\"}," +
                         "{\"outfit_id\":\"dress\",\"kind\":\"mesh\",\"unlocked_by\":[\"outfit_dress\",\"bundle_starter\"]}",
                extra: ",\"unlocked_by\":[\"char_hc_paid\",\"bundle_starter\"]")));

            var character = manifest.Characters.Single();
            CollectionAssert.AreEqual(new[] { "char_hc_paid", "bundle_starter" }, character.UnlockedBy);
            CollectionAssert.IsEmpty(character.Outfits[0].UnlockedBy, "an absent list means free");
            CollectionAssert.AreEqual(new[] { "outfit_dress", "bundle_starter" }, character.Outfits[1].UnlockedBy);
        }

        [Test]
        public void Free_item_is_an_empty_unlocking_list()
        {
            var character = LoadValid(Manifest(Entry("hc_free", extra: ",\"unlocked_by\":[]"))).Characters.Single();

            CollectionAssert.IsEmpty(character.UnlockedBy);
        }

        [Test]
        public void Malformed_unlocking_list_invalidates_the_entry()
        {
            var manifest = LoadValid(Manifest(Entry("good"), Entry("bad", extra: ",\"unlocked_by\":[7]")));

            CollectionAssert.AreEqual(new[] { "good" }, manifest.Characters.Select(c => c.Id.Value));
            Assert.AreEqual(1, _diagnostics.Warnings.Count(w => w.Code == "entry_invalid"));
        }

        [Test]
        public void Older_client_sees_the_entry_as_unavailable()
        {
            var character = LoadValid(Manifest(Entry("future", minVersion: "2.0.0"))).Characters.Single();

            Assert.IsFalse(character.IsAvailableFor(new AppVersion(1, 9, 9)));
            Assert.IsTrue(character.IsAvailableFor(new AppVersion(2, 0, 0)));
            Assert.IsTrue(character.IsAvailableFor(new AppVersion(10, 0, 0)), "numeric, not lexical, comparison");
        }

        [TestCase("{\"manifest_version\":2,\"catalog_version\":\"c\",\"characters\":[]}", "manifest_version_unsupported")]
        [TestCase("{\"catalog_version\":\"c\",\"characters\":[]}", "manifest_version_missing")]
        [TestCase("{\"manifest_version\":1,\"characters\":[]}", "catalog_version_missing")]
        [TestCase("{\"manifest_version\":1,\"catalog_version\":\"c\"}", "characters_missing")]
        [TestCase("[]", "manifest_not_object")]
        [TestCase("{\"manifest_version\":1,", "manifest_malformed:UnexpectedEnd")]
        [TestCase("{\"manifest_version\":1,\"manifest_version\":1,\"catalog_version\":\"c\",\"characters\":[]}", "manifest_malformed:DuplicateKey")]
        public void Unusable_manifest_degrades_to_content_unavailable(string json, string reason)
        {
            var result = CatalogManifestParser.Parse(json, _session);

            Assert.AreEqual(CatalogStatus.ContentUnavailable, result.Status);
            Assert.AreEqual(reason, result.Reason);
            Assert.IsNull(result.Manifest);
        }

        [Test]
        public void Invalid_entry_is_skipped_and_the_rest_of_the_catalog_loads()
        {
            var manifest = LoadValid(Manifest(
                Entry("good_1"),
                Entry("bad_version", minVersion: "1.2"),
                Entry("bad_kind", outfits: "{\"outfit_id\":\"o\",\"kind\":\"cape\"}"),
                "{\"character_id\":\"missing_fields\"}",
                Entry("good_2")));

            CollectionAssert.AreEqual(new[] { "good_1", "good_2" }, manifest.Characters.Select(c => c.Id.Value));
            Assert.AreEqual(3, _diagnostics.Warnings.Count(w => w.Code == "entry_invalid"));
        }

        [Test]
        public void Duplicate_character_id_keeps_the_first_entry()
        {
            var manifest = LoadValid(Manifest(Entry("same", "\"pose.library\""), Entry("same", "\"garment.baked_sets\"")));

            Assert.AreEqual(1, manifest.Characters.Count);
            Assert.IsTrue(manifest.Characters[0].Capabilities.Has(Capabilities.PoseLibrary));
            Assert.AreEqual(1, _diagnostics.Warnings.Count(w => w.Code == "entry_duplicate_id"));
        }

        [Test]
        public void Unknown_members_in_manifest_and_entries_are_ignored()
        {
            var json = "{\"manifest_version\":1,\"catalog_version\":\"c\",\"drops\":{\"next\":\"2026-10\"},\"characters\":[" +
                       Entry("a", extra: ",\"voice\":{\"id\":3}") + "]}";

            Assert.AreEqual(1, LoadValid(json).Characters.Count);
        }

        [Test]
        public void Parse_never_throws_on_mutated_input()
        {
            var valid = Manifest(Entry("a"), Entry("b"));
            var random = new System.Random(99);
            for (var i = 0; i < 1000; i++)
            {
                var chars = valid.ToCharArray();
                chars[random.Next(chars.Length)] = (char)random.Next(0x20, 0x7F);
                var mutated = new string(chars);
                Assert.DoesNotThrow(() => CatalogManifestParser.Parse(mutated, _session), mutated);
            }
        }

        [Test]
        public void Adding_a_character_to_the_data_needs_no_code_change()
        {
            // Seed of T-CAT-1: the same source object, reading changed data, returns the new entry.
            var path = Path.Combine(Path.GetTempPath(), "holo-catalog-" + System.Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var source = LocalJsonCatalogSource.FromFile(path, _session);
                File.WriteAllText(path, Manifest(Entry("first")), new UTF8Encoding(false));
                Assert.AreEqual(1, source.Load().Manifest.Characters.Count);

                File.WriteAllText(path, Manifest(Entry("first"), Entry("dropped_this_week")), new UTF8Encoding(false));
                CollectionAssert.AreEqual(new[] { "first", "dropped_this_week" }, source.Load().Manifest.Characters.Select(c => c.Id.Value));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void Missing_or_badly_encoded_file_degrades_to_content_unavailable()
        {
            var path = Path.Combine(Path.GetTempPath(), "holo-catalog-" + System.Guid.NewGuid().ToString("N") + ".json");
            var source = LocalJsonCatalogSource.FromFile(path, _session);
            Assert.AreEqual("manifest_missing", source.Load().Reason);

            try
            {
                File.WriteAllBytes(path, new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}' });
                Assert.AreEqual("manifest_encoding:ByteOrderMark", source.Load().Reason);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void Stub_catalog_in_the_project_loads()
        {
            var result = LocalJsonCatalogSource.FromFile("Assets/App/Catalog/Stub/catalog.json", _session).Load();

            Assert.AreEqual(CatalogStatus.Loaded, result.Status, result.Reason);
            Assert.GreaterOrEqual(result.Manifest.Characters.Count, 1);
            CollectionAssert.IsEmpty(_diagnostics.Warnings);
        }

        [TestCase("1.2.3", true)]
        [TestCase("0.0.0", true)]
        [TestCase("1.2", false)]
        [TestCase("1.2.3.4", false)]
        [TestCase("01.2.3", false)]
        [TestCase("1.-2.3", false)]
        [TestCase("v1.2.3", false)]
        [TestCase("", false)]
        public void App_version_format_is_three_numeric_components(string text, bool valid)
        {
            Assert.AreEqual(valid, AppVersion.TryParse(text, out _));
        }
    }
}
