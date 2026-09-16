using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;
using Holostudio.App.Commerce;
using Holostudio.App.Engagement;
using Holostudio.App.Shell;
using Holostudio.App.Store;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.App.Dev.Tests
{
    // The sandbox composes the shipping modules from the stub data files: this is where the modules meet before AR
    // exists, so the wiring is tested even though the panel itself is not.
    public sealed class SandboxSessionTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private sealed class FakeClock : IEngagementClock
        {
            public int Today { get; set; } = 740000;
            public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);
        }

        private sealed class FakeFrameRenderer : IFrameRenderer
        {
            public Texture2D Render(Camera camera, int width, int height, LayerMask hiddenLayers)
            {
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.SetPixels32(Enumerable.Repeat(new Color32(30, 30, 30, 255), width * height).ToArray());
                texture.Apply();
                return texture;
            }
        }

        private sealed class FakeWeatherPreview : IWeatherPreview
        {
            public string Playing { get; private set; }
            public void Play(string presetId) => Playing = presetId;
            public void Stop() => Playing = null;
        }

        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private RecordingSink _sink;
        private FakeClock _clock;
        private SandboxSession _session;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _clock = new FakeClock();
            _session = SandboxSession.Create(Application.dataPath, _sink, new FakeFrameRenderer(), _clock,
                watermark: null, random: new System.Random(7), weatherPreview: new FakeWeatherPreview());
        }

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

        private IReadOnlyList<AnalyticsEnvelope> Flush()
        {
            _session.Analytics.Flush();
            return _sink.Sent;
        }

        [Test]
        public void Stub_data_files_compose_into_a_working_session()
        {
            Assert.IsNotEmpty(_session.Catalog.Characters);
            Assert.IsNotEmpty(_session.Collection());
            Assert.IsNotEmpty(_session.PullOdds());
        }

        [Test]
        public void Collection_shows_free_characters_owned_and_paid_ones_as_silhouettes()
        {
            var collection = _session.Collection();

            var free = collection.First(i => i.Kind == CollectionItemKind.Character && i.UnlockedBy.Count == 0);
            Assert.IsTrue(free.Owned);
            Assert.IsFalse(free.ShowAsSilhouette);

            var paid = collection.FirstOrDefault(i => i.Kind == CollectionItemKind.Character && i.UnlockedBy.Count > 0);
            Assert.IsNotNull(paid, "the stub catalog needs a paid character");
            Assert.IsTrue(paid.ShowAsSilhouette);
        }

        [Test]
        public void A_promo_code_unlocks_the_item_it_grants_and_reports_a_purchase()
        {
            var before = _session.Collection().Count(i => i.Owned);

            var result = _session.Redeem("holo starter");

            Assert.AreEqual(RedeemStatus.Redeemed, result.Status);
            Assert.Greater(_session.Collection().Count(i => i.Owned), before, "the bundle unlocked something");
            Assert.IsTrue(Flush().Any(e => e.Name == "purchase_completed" && (string)e.Properties["channel"] == "promo"));
        }

        [Test]
        public void A_pull_grants_what_it_won_and_stops_offering_it_again()
        {
            var first = _session.Pull();
            Assert.AreEqual(PullStatus.Pulled, first.Status);
            Assert.IsTrue(_session.Entitlements.Owns(new Sku(first.Entry.ItemId)));

            _clock.Today += 1;
            _clock.Now = _clock.Now.AddDays(1);
            var odds = _session.PullOdds();

            Assert.IsFalse(odds.Any(o => o.Entry.ItemId == first.Entry.ItemId), "already held items leave the pool");
            Assert.AreEqual(1.0, odds.Sum(o => o.Probability), 1e-9);
        }

        [Test]
        public void Emptying_the_pool_stops_consuming_pulls_and_says_so()
        {
            for (var day = 0; day < 8; day++)
            {
                _session.Pull();
                _clock.Today += 1;
                _clock.Now = _clock.Now.AddDays(1);
            }

            var result = _session.Pull();

            Assert.AreEqual(PullStatus.NothingLeftToWin, result.Status);
            StringAssert.Contains("you have everything", _session.Log.Last());
            Assert.GreaterOrEqual(_session.Pulls.Available, 1, "an empty pool does not spend the pull");
        }

        [Test]
        public void Photos_are_watermarked_and_limited_until_photo_unlock_is_owned()
        {
            var camera = Own(new GameObject("Camera")).AddComponent<Camera>();

            for (var i = 0; i < CaptureAllowance.FreePerDay; i++)
            {
                var outcome = _session.TakePhoto(camera, 16, 16);
                Own(outcome.Photo);
                Assert.IsTrue(outcome.Watermarked);
            }

            Assert.AreEqual(CaptureStatus.DailyLimitReached, _session.TakePhoto(camera, 16, 16).Status);
            Assert.IsTrue(Flush().Any(e => e.Name == "watermark_limit_hit"));

            _session.Redeem("HOLO-STARTER"); // the starter bundle contains photo_unlock
            Assert.IsTrue(_session.PhotoUnlocked);

            var unlocked = _session.TakePhoto(camera, 16, 16);
            Own(unlocked.Photo);
            Assert.AreEqual(CaptureStatus.Captured, unlocked.Status);
            Assert.IsFalse(unlocked.Watermarked);
        }

        [Test]
        public void Beginning_and_ending_the_sandbox_reports_the_session()
        {
            _session.Begin();
            _clock.Now = _clock.Now.AddSeconds(90);
            _session.End();

            // The session's own events, in order. Begin also opens onboarding, which reports its first screen; this
            // test is about the session, so it asserts the session events rather than everything the sandbox does.
            var sessionEvents = new[] { "app_open", "session_start", "session_end" };
            CollectionAssert.AreEqual(sessionEvents, Flush().Select(e => e.Name).Where(sessionEvents.Contains));
            Assert.AreEqual(90d, (double)_sink.Sent.Single(e => e.Name == "session_end").Properties["duration_s"], 1e-6);
        }

        [Test]
        public void A_minute_of_frames_reports_one_technical_sample()
        {
            _session.Begin();
            // A second past the minute: summing 1800 frames of 1/30 s lands just under 60 s in binary floating point,
            // so the boundary would not be crossed and the sample would arrive on a later frame.
            for (var frame = 0; frame < 30 * 61; frame++) _session.Tick(1d / 30d, thermalLevel: 0.6f);

            var sent = Flush();
            var sample = sent.Single(e => e.Name == "fps_sample");
            Assert.AreEqual(1L, sample.Properties["minute"]);
            Assert.AreEqual(33.3d, (double)sample.Properties["frame_ms_p50"], 0.5);
            Assert.AreEqual("serious", (string)sent.Single(e => e.Name == "thermal_state").Properties["state"]);
        }

        [Test]
        public void Onboarding_walks_the_three_screens_and_reports_them()
        {
            Assert.IsNotNull(_session.Onboarding, "the stub catalog offers two characters to choose between");
            _session.Begin();
            _session.Onboarding.ContinueFromWelcome();
            _session.Onboarding.ChooseCharacter(_session.Onboarding.StarterCharacters[0]);
            _session.Onboarding.CameraPermissionResult(granted: true);

            var sent = Flush();
            CollectionAssert.AreEqual(new[] { 0L, 1L, 2L },
                sent.Where(e => e.Name == "onboarding_step").Select(e => e.Properties["index"]));
            Assert.AreEqual("granted", sent.Single(e => e.Name == "camera_permission").Properties["result"]);
        }

        [Test]
        public void The_daily_photo_limit_opens_the_store_from_its_own_entry_point()
        {
            var camera = Own(new GameObject("Camera")).AddComponent<Camera>();
            for (var i = 0; i < CaptureAllowance.FreePerDay; i++) Own(_session.TakePhoto(camera, 16, 16).Photo);

            _session.TakePhoto(camera, 16, 16);

            Assert.AreEqual(PaywallTrigger.DailyPhotoLimit, _session.LastPaywall);
            Assert.AreEqual("daily_photo_limit",
                Flush().Last(e => e.Name == "store_opened").Properties["entry_point"]);
        }

        [Test]
        public void Weather_that_is_not_owned_opens_the_store_instead_of_playing()
        {
            Assert.IsFalse(_session.TryApplyWeather("weather_snow"));
            Assert.AreEqual(PaywallTrigger.LockedWeather, _session.LastPaywall);

            _session.Redeem("HOLO-RAIN"); // grants weather_rain
            Assert.IsTrue(_session.TryApplyWeather("weather_rain"));
            Assert.IsTrue(Flush().Any(e => e.Name == "weather_applied"));
        }

        [Test]
        public void A_silhouette_tapped_in_the_collection_opens_the_store()
        {
            var locked = _session.Collection().First(i => i.ShowAsSilhouette && i.UnlockedBy.Count > 0);

            _session.TapCollectionItem(locked);

            Assert.AreEqual(PaywallTrigger.CollectionSilhouette, _session.LastPaywall);
        }

        [Test]
        public void The_shelf_shows_the_stub_prices_and_marks_what_is_owned()
        {
            _session.Redeem("HOLO-STARTER");

            var items = _session.Store.Shelves().Values.SelectMany(i => i).ToList();
            var bundle = items.Single(i => i.Sku.Value == "bundle_starter");
            Assert.AreEqual("$9.99", bundle.Price.Value.Localised);
            Assert.IsTrue(bundle.Owned);
            Assert.IsTrue(items.Single(i => i.Sku.Value == "photo_unlock").Owned, "the bundle contained it");
        }

        [Test]
        public void Every_sandbox_action_reaches_analytics()
        {
            var camera = Own(new GameObject("Camera")).AddComponent<Camera>();
            // A photo is shared from its file, as the sandbox button does: sharing without a saved file is refused.
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holo-sandbox-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                _session.OpenCollection();
                _session.TapCollectionItem(_session.Collection().First(i => i.ShowAsSilhouette && i.UnlockedBy.Count > 0));
                Own(_session.TakePhoto(camera, 16, 16, path).Photo);
                _session.Pull();
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }

            var names = Flush().Select(e => e.Name).ToList();

            foreach (var expected in new[]
                     { "collection_opened", "locked_item_tapped", "first_photo", "photo_exported", "share_initiated", "daily_pull" })
                Assert.Contains(expected, names, $"'{expected}' never reached analytics");
        }

        [Test]
        public void Nothing_the_sandbox_emits_is_refused_by_analytics()
        {
            WalkTheWholeLoop();

            CollectionAssert.IsEmpty(_session.AnalyticsProblems,
                "analytics refused something: an undeclared property, a value of the wrong type, or an undeclared event");
        }

        [Test]
        public void Every_event_the_sandbox_emits_carries_all_the_properties_it_declares()
        {
            // Track accepts an event that omits a declared property: a mistyped property name at the call site ships an
            // event with a hole where a value should be, and nothing anywhere fails. The unit tests check that the
            // service drops what it must; this checks what the composed application actually emitted against what the
            // schema promises a report will find.
            WalkTheWholeLoop();
            var emitted = Flush();

            Assert.GreaterOrEqual(emitted.Select(e => e.Name).Distinct().Count(), 15,
                "the walk stopped covering the loop, and this check passes trivially on events nobody sent");
            foreach (var envelope in emitted)
                CollectionAssert.AreEquivalent(AnalyticsSchema.PropertiesOf(envelope.Name).ToList(),
                    envelope.Properties.Keys.ToList(), $"'{envelope.Name}' did not carry what it declares");
        }

        /// <summary>
        /// As much of the product loop as the sandbox can drive: onboarding, the collection, a silhouette, weather that
        /// is locked and then owned, a preview, a pull, a redeemed code, photos up to the daily limit, and a minute of
        /// frames. The AR events are absent because the sandbox has no AR session; their bridge is tested in the shell.
        /// </summary>
        private void WalkTheWholeLoop()
        {
            var camera = Own(new GameObject("Camera")).AddComponent<Camera>();
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holo-walk-" + Guid.NewGuid().ToString("N") + ".png");

            try
            {
                _session.Begin();
                _session.Onboarding.ContinueFromWelcome();
                _session.Onboarding.ChooseCharacter(_session.Onboarding.StarterCharacters[0]);
                _session.Onboarding.CameraPermissionResult(granted: true);

                _session.OpenCollection();
                _session.TapCollectionItem(_session.Collection().First(i => i.ShowAsSilhouette && i.UnlockedBy.Count > 0));

                _session.TryApplyWeather("weather_snow"); // not owned: opens the store instead of playing
                _session.PreviewWeather(
                    _session.Store.Shelves().Values.SelectMany(i => i).First(i => i.Sku.Value == "weather_snow"),
                    "weather_snow");
                _session.Redeem("HOLO-RAIN");
                _session.TryApplyWeather("weather_rain");
                _session.Pull();

                Own(_session.TakePhoto(camera, 16, 16, path).Photo); // saved, so it can be shared
                for (var i = 1; i < CaptureAllowance.FreePerDay; i++) Own(_session.TakePhoto(camera, 16, 16).Photo);
                _session.TakePhoto(camera, 16, 16); // over the limit: a paywall, not a wall

                for (var frame = 0; frame < 30 * 61; frame++) _session.Tick(1d / 30d, thermalLevel: 0.6f);
                _session.End();
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
        }
    }
}
