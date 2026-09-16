using System;
using System.Collections.Generic;
using Holostudio.App.Commerce;
using Holostudio.App.Store;
using Holostudio.Avatar.Core;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.App.Shell.Tests
{
    // 07: anything worn or applied is previewable on the user's own character before purchase, and declining reverts.
    public sealed class StorePreviewTests
    {
        private sealed class RecordingWeather : IWeatherPreview
        {
            public readonly List<string> Actions = new List<string>();
            public void Play(string presetId) => Actions.Add("play:" + presetId);
            public void Stop() => Actions.Add("stop");
        }

        /// <summary>An avatar that accepts outfit changes, as a character with baked sets does.</summary>
        private sealed class PreviewAvatar : IAvatarInstance
        {
            private readonly GameObject _root = new GameObject("PreviewAvatar");
            private readonly HashSet<string> _outfits;

            public PreviewAvatar(params string[] outfits)
            {
                _outfits = new HashSet<string>(outfits, StringComparer.Ordinal);
                Reference = AvatarReference.Create(new AvatarSourceId("test"), new CharacterId("c"), new OutfitId("default"), new PoseId("p"));
                Outputs = new DerivedOutputs(new AvatarDimensions(1.7f, 0.4f), Array.Empty<BodyCapsule>());
            }

            public AvatarReference Reference { get; private set; }
            public ICapabilitySet Capabilities => CapabilitySet.Empty;
            public Transform Root => _root != null ? _root.transform : null;
            public AvatarActivity Activity => AvatarActivity.None;
            public AvatarFault Fault => AvatarFault.None;
            public DerivedOutputs Outputs { get; }
            public IReadOnlyList<IAvatarSurface> Surfaces => Array.Empty<IAvatarSurface>();
            public event Action<IAvatarInstance> StateChanged;

            public ApplyResult Apply(AvatarReference target)
            {
                if (target == null || !_outfits.Contains(target.Outfit.Value)) return ApplyResult.Rejected;
                Reference = target;
                StateChanged?.Invoke(this);
                return ApplyResult.Accepted;
            }

            public bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet
            {
                facet = null;
                return false;
            }

            public void Dispose()
            {
                StateChanged = null;
                if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            }
        }

        private static StoreItem Item(string sku, bool previewable = true) =>
            new StoreItem(new Sku(sku), StoreSection.Outfits, owned: false, price: null, previewable: previewable,
                contents: null, bundleSavingPercent: null);

        private PreviewAvatar _avatar;

        [SetUp]
        public void SetUp() => _avatar = new PreviewAvatar("default", "dress");

        [TearDown]
        public void TearDown() => _avatar.Dispose();

        [Test]
        public void An_unowned_outfit_can_be_tried_on()
        {
            var preview = new StorePreview();

            Assert.IsTrue(preview.PreviewOutfit(Item("outfit_dress"), _avatar, new OutfitId("dress")));

            Assert.AreEqual("dress", _avatar.Reference.Outfit.Value, "ownership is a shell concern, not the avatar's");
            Assert.IsTrue(preview.IsPreviewing);
            Assert.AreEqual("outfit_dress", preview.PreviewingSku);
        }

        [Test]
        public void Declining_puts_the_character_back()
        {
            var preview = new StorePreview();
            preview.PreviewOutfit(Item("outfit_dress"), _avatar, new OutfitId("dress"));

            preview.Cancel();

            Assert.AreEqual("default", _avatar.Reference.Outfit.Value);
            Assert.IsFalse(preview.IsPreviewing);
        }

        [Test]
        public void Buying_keeps_what_is_on_screen()
        {
            var preview = new StorePreview();
            preview.PreviewOutfit(Item("outfit_dress"), _avatar, new OutfitId("dress"));

            preview.Keep();
            preview.Cancel(); // a later cancel must not undo a purchase

            Assert.AreEqual("dress", _avatar.Reference.Outfit.Value);
            Assert.IsFalse(preview.IsPreviewing);
        }

        [Test]
        public void Trying_a_second_outfit_reverts_the_first_and_still_shows_the_second()
        {
            var avatar = new PreviewAvatar("default", "dress", "coat");
            try
            {
                var preview = new StorePreview();
                preview.PreviewOutfit(Item("outfit_dress"), avatar, new OutfitId("dress"));

                Assert.IsTrue(preview.PreviewOutfit(Item("outfit_coat"), avatar, new OutfitId("coat")));
                Assert.AreEqual("coat", avatar.Reference.Outfit.Value, "the second preview is what is on screen");
                Assert.AreEqual("outfit_coat", preview.PreviewingSku);

                preview.Cancel();
                Assert.AreEqual("default", avatar.Reference.Outfit.Value, "declining goes back to what the user owned");
            }
            finally
            {
                avatar.Dispose();
            }
        }

        [Test]
        public void An_outfit_the_avatar_refuses_changes_nothing()
        {
            var preview = new StorePreview();

            Assert.IsFalse(preview.PreviewOutfit(Item("outfit_swimwear"), _avatar, new OutfitId("swimwear")));

            Assert.AreEqual("default", _avatar.Reference.Outfit.Value);
            Assert.IsFalse(preview.IsPreviewing);
        }

        [Test]
        public void Something_that_cannot_be_previewed_is_refused()
        {
            var preview = new StorePreview();

            Assert.IsFalse(preview.PreviewOutfit(Item("photo_unlock", previewable: false), _avatar, new OutfitId("dress")));
            Assert.IsFalse(preview.PreviewOutfit(null, _avatar, new OutfitId("dress")));
            Assert.AreEqual("default", _avatar.Reference.Outfit.Value);
        }

        [Test]
        public void Weather_is_previewed_and_the_previous_one_comes_back()
        {
            var weather = new RecordingWeather();
            var preview = new StorePreview(weather);

            Assert.IsTrue(preview.PreviewWeather(Item("weather_snow"), "snow", currentPresetId: "rain"));
            preview.Cancel();

            CollectionAssert.AreEqual(new[] { "play:snow", "play:rain" }, weather.Actions);
        }

        [Test]
        public void Weather_previewed_over_nothing_stops_when_declined()
        {
            var weather = new RecordingWeather();
            var preview = new StorePreview(weather);

            preview.PreviewWeather(Item("weather_snow"), "snow");
            preview.Cancel();

            CollectionAssert.AreEqual(new[] { "play:snow", "stop" }, weather.Actions);
        }

        [Test]
        public void Without_a_weather_system_a_weather_preview_is_refused_rather_than_ignored()
        {
            var preview = new StorePreview();

            Assert.IsFalse(preview.PreviewWeather(Item("weather_snow"), "snow"));
            Assert.IsFalse(preview.IsPreviewing);
        }
    }
}
