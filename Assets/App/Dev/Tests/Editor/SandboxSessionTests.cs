using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;
using Holostudio.App.Commerce;
using Holostudio.App.Engagement;
using Holostudio.App.Shell;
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
                watermark: null, random: new System.Random(7));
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

            var sent = Flush().Select(e => e.Name).ToList();
            CollectionAssert.AreEqual(new[] { "app_open", "session_start", "session_end" }, sent.Where(n => n != "fps_sample"));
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
        public void Every_sandbox_action_reaches_analytics()
        {
            var camera = Own(new GameObject("Camera")).AddComponent<Camera>();
            // A photo is shared from its file, as the sandbox button does: sharing without a saved file is refused.
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "holo-sandbox-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                _session.OpenCollection();
                _session.TapLockedItem(_session.Collection().First(i => i.ShowAsSilhouette && i.UnlockedBy.Count > 0));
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
    }
}
