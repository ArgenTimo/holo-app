using System;
using System.Collections.Generic;

namespace Holostudio.App.Engagement
{
    public enum PullStatus
    {
        Pulled = 0,
        NoPullAvailable = 1,

        /// <summary>Every pool item is already held. The pull is not consumed.</summary>
        NothingLeftToWin = 2,
    }

    public readonly struct PullResult
    {
        public PullResult(PullStatus status, PullPoolEntry entry)
        {
            Status = status;
            Entry = entry;
        }

        public PullStatus Status { get; }

        /// <summary>The item won, when <see cref="Status"/> is <see cref="PullStatus.Pulled"/>.</summary>
        public PullPoolEntry Entry { get; }
    }

    /// <summary>The probability of one pool entry, shown to the user before pulling (08 §8.5).</summary>
    public readonly struct PullOdds
    {
        public PullOdds(PullPoolEntry entry, double probability)
        {
            Entry = entry;
            Probability = probability;
        }

        public PullPoolEntry Entry { get; }
        public double Probability { get; }
    }

    /// <summary>
    /// One free pull per day, accumulating up to five and never expiring; no streaks (08 §8.5). Items the user already
    /// holds are excluded from the draw, and the odds shown are the odds actually used (decision 0010). Knows nothing
    /// about entitlements: the shell supplies which items are held and grants the result.
    /// </summary>
    public sealed class DailyPulls
    {
        public const int MaxAccumulated = 5;

        /// <summary>Minimum wall-clock time between accruals, on top of the calendar day (decision 0010).</summary>
        public static readonly TimeSpan MinimumInterval = TimeSpan.FromHours(20);

        private readonly EngagementState _state;
        private readonly IEngagementClock _clock;
        private readonly PullPool _pool;
        private readonly Random _random;

        public DailyPulls(EngagementState state, IEngagementClock clock, PullPool pool, Random random = null)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _pool = pool ?? throw new ArgumentNullException(nameof(pool));
            _random = random ?? new Random();
        }

        /// <summary>Unused pulls after accruing any days that have passed.</summary>
        public int Available
        {
            get
            {
                Accrue();
                return _state.pullsAvailable;
            }
        }

        /// <summary>Current odds given what the user holds. Probabilities sum to 1 unless nothing is left to win.</summary>
        public IReadOnlyList<PullOdds> Odds(Func<string, bool> isHeld)
        {
            var candidates = Candidates(isHeld, out var total);
            var odds = new List<PullOdds>(candidates.Count);
            foreach (var entry in candidates) odds.Add(new PullOdds(entry, entry.Weight / total));
            return odds;
        }

        public PullResult Pull(Func<string, bool> isHeld)
        {
            Accrue();
            if (_state.pullsAvailable <= 0) return new PullResult(PullStatus.NoPullAvailable, null);

            var candidates = Candidates(isHeld, out var total);
            if (candidates.Count == 0) return new PullResult(PullStatus.NothingLeftToWin, null);

            var roll = _random.NextDouble() * total;
            var chosen = candidates[candidates.Count - 1];
            foreach (var entry in candidates)
            {
                if (roll < entry.Weight) { chosen = entry; break; }
                roll -= entry.Weight;
            }

            _state.pullsAvailable--;
            return new PullResult(PullStatus.Pulled, chosen);
        }

        private void Accrue()
        {
            var today = _clock.Today;
            var now = _clock.Now.UtcTicks;
            if (_state.lastAccrualDay < 0)
            {
                _state.lastAccrualDay = today;
                _state.lastAccrualTicks = now;
                _state.pullsAvailable = Math.Min(MaxAccumulated, Math.Max(_state.pullsAvailable, 1));
                return;
            }

            // A clock moved backwards accrues nothing and does not rewind the accrual day.
            if (today <= _state.lastAccrualDay) return;

            // A new calendar day is not enough: at least MinimumIntervalHours must have passed since the last accrual,
            // so moving the clock forward by a day does not hand out a pull (decision 0010).
            if (now - _state.lastAccrualTicks < MinimumInterval.Ticks) return;

            var days = (long)today - _state.lastAccrualDay;
            _state.pullsAvailable = (int)Math.Min(MaxAccumulated, _state.pullsAvailable + days);
            _state.lastAccrualDay = today;
            _state.lastAccrualTicks = now;
        }

        private List<PullPoolEntry> Candidates(Func<string, bool> isHeld, out double totalWeight)
        {
            var candidates = new List<PullPoolEntry>();
            totalWeight = 0;
            foreach (var entry in _pool.Entries)
            {
                if (isHeld != null && isHeld(entry.ItemId)) continue;
                candidates.Add(entry);
                totalWeight += entry.Weight;
            }

            return candidates;
        }
    }

    public readonly struct CaptureDecision
    {
        public CaptureDecision(bool allowed, bool watermarked, int remainingToday)
        {
            Allowed = allowed;
            Watermarked = watermarked;
            RemainingToday = remainingToday;
        }

        public bool Allowed { get; }
        public bool Watermarked { get; }

        /// <summary>Free captures left today; <see cref="int.MaxValue"/> with photo unlock.</summary>
        public int RemainingToday { get; }
    }

    /// <summary>Five watermarked photos per day on the free tier; unlimited and unwatermarked with photo unlock (08 §8.2, 07 §7.4).</summary>
    public sealed class CaptureAllowance
    {
        public const int FreePerDay = 5;

        private readonly EngagementState _state;
        private readonly IEngagementClock _clock;

        public CaptureAllowance(EngagementState state, IEngagementClock clock)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <summary>What a capture would be now, without taking it.</summary>
        public CaptureDecision Check(bool photoUnlocked)
        {
            if (photoUnlocked) return new CaptureDecision(true, false, int.MaxValue);
            Roll();
            var remaining = Math.Max(0, FreePerDay - _state.capturesToday);
            return new CaptureDecision(remaining > 0, true, remaining);
        }

        /// <summary>Takes a capture if allowed. Captures with photo unlock are not counted.</summary>
        public CaptureDecision Capture(bool photoUnlocked)
        {
            var decision = Check(photoUnlocked);
            if (!decision.Allowed || photoUnlocked) return decision;
            _state.capturesToday++;
            return new CaptureDecision(true, true, decision.RemainingToday - 1);
        }

        private void Roll()
        {
            var today = _clock.Today;
            if (today == _state.captureDay) return;
            _state.captureDay = today;
            _state.capturesToday = 0;
        }
    }
}
