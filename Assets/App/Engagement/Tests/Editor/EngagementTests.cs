using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Holostudio.App.Engagement.Tests
{
    // 08 §8.5 daily pull, §8.2 capture limit, 07 §7.4 free tier photos.
    public sealed class EngagementTests
    {
        private sealed class FakeClock : IEngagementClock
        {
            private int _today = 740000;

            public int Today
            {
                get => _today;
                set
                {
                    // Moving the calendar day also moves the wall clock by the same amount, as it would in life.
                    Now = Now.AddDays(value - _today);
                    _today = value;
                }
            }

            public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);
        }

        private const string Pool = @"{""pool_version"":1,""entries"":[
            {""item"":""pose_a"",""kind"":""pose"",""rarity"":""common"",""weight"":60},
            {""item"":""weather_snow"",""kind"":""weather_preset"",""rarity"":""rare"",""weight"":30},
            {""item"":""outfit_alt"",""kind"":""outfit_texture"",""rarity"":""uncommon"",""weight"":10}]}";

        private FakeClock _clock;
        private EngagementState _state;
        private PullPool _pool;

        [SetUp]
        public void SetUp()
        {
            _clock = new FakeClock();
            _state = new EngagementState();
            _pool = PullPool.Parse(Pool, out var reason);
            Assert.IsNotNull(_pool, reason);
        }

        private DailyPulls Pulls(int seed = 1) => new DailyPulls(_state, _clock, _pool, new Random(seed));

        private static bool NothingHeld(string _) => false;

        [Test]
        public void First_launch_has_one_pull()
        {
            Assert.AreEqual(1, Pulls().Available);
        }

        [Test]
        public void One_pull_accrues_per_day_up_to_five_and_never_expires()
        {
            var pulls = Pulls();
            Assert.AreEqual(1, pulls.Available);

            _clock.Today += 1;
            Assert.AreEqual(2, pulls.Available);

            _clock.Today += 30; // a month away
            Assert.AreEqual(DailyPulls.MaxAccumulated, pulls.Available, "accumulates to the cap, never expires below it");
        }

        [Test]
        public void Checking_the_same_day_twice_does_not_accrue_twice()
        {
            var pulls = Pulls();
            Assert.AreEqual(1, pulls.Available, "first launch"); // the first access is the first launch
            _clock.Today += 1;
            Assert.AreEqual(2, pulls.Available);
            Assert.AreEqual(2, pulls.Available);
        }

        [Test]
        public void Pulling_consumes_one_and_absence_is_never_punished()
        {
            var pulls = Pulls();
            Assert.AreEqual(PullStatus.Pulled, pulls.Pull(NothingHeld).Status);
            Assert.AreEqual(PullStatus.NoPullAvailable, pulls.Pull(NothingHeld).Status);

            _clock.Today += 3;
            Assert.AreEqual(3, pulls.Available, "no streak reset: missed days still accrue");
        }

        [Test]
        public void Moving_the_clock_backwards_accrues_nothing_and_rewinds_nothing()
        {
            var pulls = Pulls();
            pulls.Pull(NothingHeld);
            _clock.Today -= 10;
            Assert.AreEqual(0, pulls.Available);

            _clock.Today += 10;
            Assert.AreEqual(0, pulls.Available, "returning to the real date is not a new day");
            _clock.Today += 1;
            Assert.AreEqual(1, pulls.Available);
        }

        [Test]
        public void A_new_calendar_day_less_than_twenty_hours_after_the_last_accrual_grants_nothing()
        {
            // Clock moved forward past midnight right after a pull: a new date, but not a new day of use.
            var pulls = Pulls();
            Assert.AreEqual(1, pulls.Available);
            _clock.Now = _clock.Now.AddHours(4);
            _clock.Today += 1;
            _clock.Now = _clock.Now.AddDays(-1); // undo the fake clock's automatic day shift: only 4 hours passed

            Assert.AreEqual(1, pulls.Available);

            _clock.Now = _clock.Now.AddHours(17); // 21 hours since the accrual
            Assert.AreEqual(2, pulls.Available);
        }

        [Test]
        public void Twenty_hours_alone_are_not_enough_without_a_new_day()
        {
            var pulls = Pulls();
            Assert.AreEqual(1, pulls.Available);
            _clock.Now = _clock.Now.AddHours(23);

            Assert.AreEqual(1, pulls.Available, "same calendar day");
        }

        [Test]
        public void Normal_daily_use_accrues_every_day()
        {
            var pulls = Pulls();
            Assert.AreEqual(1, pulls.Available);
            for (var day = 0; day < 4; day++)
            {
                _clock.Today += 1; // the fake clock advances the wall clock by 24 hours with the date
                pulls.Pull(NothingHeld);
            }

            Assert.AreEqual(1, pulls.Available, "one accrual and one pull per day");
        }

        [Test]
        public void Odds_are_shown_and_sum_to_one()
        {
            var odds = Pulls().Odds(NothingHeld);

            Assert.AreEqual(1.0, odds.Sum(o => o.Probability), 1e-9);
            Assert.AreEqual(0.6, odds.Single(o => o.Entry.ItemId == "pose_a").Probability, 1e-9);
        }

        [Test]
        public void Held_items_are_excluded_and_the_shown_odds_are_the_ones_used()
        {
            var pulls = Pulls();
            Assert.AreEqual(1, pulls.Available, "first launch"); // start the accrual clock before moving days forward
            Func<string, bool> holdsPose = id => id == "pose_a";

            var odds = pulls.Odds(holdsPose);
            Assert.IsFalse(odds.Any(o => o.Entry.ItemId == "pose_a"));
            Assert.AreEqual(0.75, odds.Single(o => o.Entry.ItemId == "weather_snow").Probability, 1e-9);

            _clock.Today += 400;
            for (var i = 0; i < DailyPulls.MaxAccumulated; i++)
                Assert.AreNotEqual("pose_a", pulls.Pull(holdsPose).Entry.ItemId);
        }

        [Test]
        public void Draw_frequencies_match_the_shown_odds()
        {
            var counts = new Dictionary<string, int>();
            for (var seed = 0; seed < 4000; seed++)
            {
                var state = new EngagementState();
                var result = new DailyPulls(state, _clock, _pool, new Random(seed)).Pull(NothingHeld);
                counts[result.Entry.ItemId] = counts.TryGetValue(result.Entry.ItemId, out var n) ? n + 1 : 1;
            }

            foreach (var odds in Pulls().Odds(NothingHeld))
                Assert.AreEqual(odds.Probability, counts[odds.Entry.ItemId] / 4000.0, 0.03, odds.Entry.ItemId);
        }

        [Test]
        public void Nothing_left_to_win_does_not_consume_the_pull()
        {
            var pulls = Pulls();

            Assert.AreEqual(PullStatus.NothingLeftToWin, pulls.Pull(_ => true).Status);
            Assert.AreEqual(1, pulls.Available);
        }

        [Test]
        public void Characters_and_mesh_variants_cannot_enter_the_pool()
        {
            var skipped = new List<string>();
            var pool = PullPool.Parse(@"{""pool_version"":1,""entries"":[
                {""item"":""char_x"",""kind"":""character"",""rarity"":""legendary"",""weight"":1},
                {""item"":""dress_mesh"",""kind"":""outfit_mesh"",""rarity"":""rare"",""weight"":1},
                {""item"":""pose_b"",""kind"":""pose"",""rarity"":""common"",""weight"":5},
                {""item"":""zero"",""kind"":""pose"",""rarity"":""common"",""weight"":0}]}", out var reason, skipped);

            Assert.IsNotNull(pool, reason);
            CollectionAssert.AreEqual(new[] { "pose_b" }, pool.Entries.Select(e => e.ItemId));
            Assert.AreEqual(3, skipped.Count);
        }

        [Test]
        public void Stub_pool_in_the_project_loads_completely()
        {
            var skipped = new List<string>();
            var pool = PullPool.Parse(File.ReadAllText("Assets/App/Engagement/Stub/pull_pool.json"), out var reason, skipped);

            Assert.IsNotNull(pool, reason);
            CollectionAssert.IsEmpty(skipped);
        }

        [Test]
        public void Free_tier_gets_five_watermarked_photos_a_day()
        {
            var captures = new CaptureAllowance(_state, _clock);
            for (var i = 0; i < CaptureAllowance.FreePerDay; i++)
            {
                var decision = captures.Capture(photoUnlocked: false);
                Assert.IsTrue(decision.Allowed);
                Assert.IsTrue(decision.Watermarked);
                Assert.AreEqual(CaptureAllowance.FreePerDay - i - 1, decision.RemainingToday);
            }

            Assert.IsFalse(captures.Capture(photoUnlocked: false).Allowed);

            _clock.Today += 1;
            Assert.IsTrue(captures.Check(photoUnlocked: false).Allowed, "the limit resets the next day");
        }

        [Test]
        public void Photo_unlock_is_unlimited_and_unwatermarked_and_uses_no_free_captures()
        {
            var captures = new CaptureAllowance(_state, _clock);
            for (var i = 0; i < 50; i++)
            {
                var decision = captures.Capture(photoUnlocked: true);
                Assert.IsTrue(decision.Allowed);
                Assert.IsFalse(decision.Watermarked);
            }

            Assert.AreEqual(CaptureAllowance.FreePerDay, captures.Check(photoUnlocked: false).RemainingToday);
        }

        [Test]
        public void Local_calendar_day_changes_at_local_midnight()
        {
            var beforeMidnight = LocalCalendarClock.DayNumber(new DateTime(2026, 9, 15, 23, 59, 0));
            var afterMidnight = LocalCalendarClock.DayNumber(new DateTime(2026, 9, 16, 0, 1, 0));

            Assert.AreEqual(beforeMidnight + 1, afterMidnight);
        }

        [Test]
        public void Minimum_interval_between_accruals_is_twenty_hours()
        {
            Assert.AreEqual(TimeSpan.FromHours(20), DailyPulls.MinimumInterval);
        }
    }
}
