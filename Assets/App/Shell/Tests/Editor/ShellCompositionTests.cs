using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Catalog;
using Holostudio.Avatar.Baked;
using Holostudio.Avatar.Core;
using Holostudio.Avatar.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.App.Shell.Tests
{
    // Shell composition: source selection (I1 construction), catalog + baked join (02 §2.3), presentation analytics (09).
    public sealed class ShellCompositionTests
    {
        private sealed class RecordingSource : IAvatarSource
        {
            public RecordingSource(string id) => Id = new AvatarSourceId(id);
            public AvatarSourceId Id { get; }
            public readonly List<AvatarReference> Resolved = new List<AvatarReference>();

            public ResolveResult Resolve(AvatarReference reference)
            {
                Resolved.Add(reference);
                return ResolveResult.Failed(ResolveStatus.UnknownCharacter);
            }
        }

        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in _owned) if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
            _owned.Clear();
        }

        private T Own<T>(T obj) where T : UnityEngine.Object
        {
            _owned.Add(obj);
            return obj;
        }

        private static AvatarReference Reference(string source, string character = "hc_1") =>
            AvatarReference.Create(new AvatarSourceId(source), new CharacterId(character), new OutfitId("o1"), new PoseId("p1"));

        [Test]
        public void Registry_routes_each_reference_to_the_source_it_names()
        {
            var baked = new RecordingSource("baked");
            var editor = new RecordingSource("editor");
            var registry = new AvatarSourceRegistry();
            registry.Register(baked);
            registry.Register(editor);

            registry.Resolve(Reference("baked"));
            registry.Resolve(Reference("editor"));

            Assert.AreEqual(1, baked.Resolved.Count);
            Assert.AreEqual(1, editor.Resolved.Count);
        }

        [Test]
        public void Unregistered_source_or_null_reference_fails_without_throwing()
        {
            var registry = new AvatarSourceRegistry();

            Assert.AreEqual(ResolveStatus.SourceMismatch, registry.Resolve(Reference("from_a_newer_client")).Status);
            Assert.AreEqual(ResolveStatus.ContentUnavailable, registry.Resolve(null).Status);
        }

        [Test]
        public void Registering_the_same_source_twice_is_a_programming_error()
        {
            var registry = new AvatarSourceRegistry();
            registry.Register(new RecordingSource("baked"));

            Assert.Throws<ArgumentException>(() => registry.Register(new RecordingSource("baked")));
        }

        private CatalogManifest Manifest(string minAppVersion = "0.1.0")
        {
            var json = "{\"manifest_version\":1,\"catalog_version\":\"c1\",\"characters\":[{\"character_id\":\"hc_1\"," +
                       "\"capabilities\":[\"garment.baked_sets\",\"pose.library\"],\"min_app_version\":\"" + minAppVersion + "\"," +
                       "\"outfits\":[{\"outfit_id\":\"o1\",\"kind\":\"texture\"},{\"outfit_id\":\"o2\",\"kind\":\"mesh\"}]," +
                       "\"available_poses\":[\"p1\",\"p2\"],\"bundle_ref\":\"b\",\"content_hash\":\"h\"}]}";
            var result = CatalogManifestParser.Parse(json, new CatalogSession(new NullDiagnostics()));
            Assert.AreEqual(CatalogStatus.Loaded, result.Status, result.Reason);
            return result.Manifest;
        }

        private sealed class NullDiagnostics : ICatalogDiagnostics
        {
            public void Warn(string code, string detail) { }
        }

        private BakedDefinitionRegistry Registry(params string[] characterIds)
        {
            var registry = Own(ScriptableObject.CreateInstance<BakedDefinitionRegistry>());
            registry.poseLibrary = Own(ScriptableObject.CreateInstance<BakedPoseLibrary>());
            foreach (var id in characterIds)
            {
                var definition = Own(ScriptableObject.CreateInstance<BakedCharacterDefinition>());
                definition.characterId = id;
                registry.definitions.Add(definition);
            }

            return registry;
        }

        [Test]
        public void Content_joins_catalog_declarations_with_the_baked_definition()
        {
            var registry = Registry("hc_1");
            var provider = new CatalogBakedContentProvider(Manifest(), registry, new AppVersion(0, 1, 0));

            Assert.IsTrue(provider.TryGet(new CharacterId("hc_1"), out var content));
            Assert.AreSame(registry.definitions[0], content.Definition);
            Assert.AreSame(registry.poseLibrary, content.PoseLibrary);
            Assert.IsTrue(content.Capabilities.Has(Capabilities.PoseLibrary), "capabilities come from the catalog entry");
            CollectionAssert.AreEqual(new[] { "o1", "o2" }, content.CatalogOutfits.Select(o => o.Value));
            CollectionAssert.AreEqual(new[] { "p1", "p2" }, content.AvailablePoses.Select(p => p.Value));
        }

        [Test]
        public void Entry_newer_than_the_client_is_not_offered()
        {
            var provider = new CatalogBakedContentProvider(Manifest("9.0.0"), Registry("hc_1"), new AppVersion(0, 1, 0));

            Assert.IsFalse(provider.TryGet(new CharacterId("hc_1"), out _));
        }

        [Test]
        public void Catalog_entry_without_a_definition_is_not_offered()
        {
            var provider = new CatalogBakedContentProvider(Manifest(), Registry("someone_else"), new AppVersion(0, 1, 0));

            Assert.IsFalse(provider.TryGet(new CharacterId("hc_1"), out _));
            Assert.IsFalse(provider.TryGet(new CharacterId("not_in_catalog"), out _));
        }

        private (HologramPresenter Presenter, RecordingSink Sink, AnalyticsService Analytics) PresenterWithAnalytics()
        {
            var config = Own(ScriptableObject.CreateInstance<PresentationConfig>());
            var presenter = Own(new GameObject("Presenter")).AddComponent<HologramPresenter>();
            presenter.Initialise(config);
            var sink = new RecordingSink();
            var analytics = new AnalyticsService(sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            return (presenter, sink, analytics);
        }

        [Test]
        public void Mode_changes_are_tracked_and_solid_signals_hypothesis_h4()
        {
            var (presenter, sink, analytics) = PresenterWithAnalytics();
            using (new PresentationAnalyticsBridge(presenter, analytics))
            {
                presenter.Mode = PresentationMode.Solid;
                presenter.Mode = PresentationMode.Hologram;
            }

            analytics.Flush();
            CollectionAssert.AreEqual(
                new[] { "presentation_mode_changed", "solid_mode_enabled", "presentation_mode_changed" },
                sink.Sent.Select(e => e.Name));
            Assert.AreEqual("solid", sink.Sent[0].Properties["mode"]);
            Assert.AreEqual("hologram", sink.Sent[2].Properties["mode"]);
        }

        [Test]
        public void Glitch_sources_are_tracked_once_per_input_per_interval()
        {
            var (presenter, sink, analytics) = PresenterWithAnalytics();
            var now = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
            using (new PresentationAnalyticsBridge(presenter, analytics, () => now, glitchIntervalSeconds: 60))
            {
                for (var i = 0; i < 5; i++)
                {
                    presenter.Mixer.SetHeld(GlitchInputs.Rebuild, true);
                    presenter.Mixer.SetHeld(GlitchInputs.Rebuild, false);
                    presenter.Step(1f);
                }

                presenter.Mixer.SetHeld(GlitchInputs.OutfitChange, true);
                now = now.AddSeconds(61);
                presenter.Mixer.SetHeld(GlitchInputs.Rebuild, true);
            }

            analytics.Flush();
            var inputs = sink.Sent.Where(e => e.Name == "glitch_triggered").Select(e => (string)e.Properties["input"]).ToList();
            CollectionAssert.AreEqual(new[] { "rebuild", "outfit_change", "rebuild" }, inputs);
        }

        [Test]
        public void Disposed_bridge_stops_tracking()
        {
            var (presenter, sink, analytics) = PresenterWithAnalytics();
            new PresentationAnalyticsBridge(presenter, analytics).Dispose();

            presenter.Mode = PresentationMode.Solid;
            analytics.Flush();

            Assert.IsEmpty(sink.Sent);
        }
    }
}
