using System;

namespace Holostudio.App.Engagement
{
    /// <summary>
    /// The day used by daily pulls and the daily capture limit: the device's local calendar date (decision 0010).
    /// Expressed as a day number so state is small and comparisons are arithmetic.
    /// </summary>
    public interface IEngagementClock
    {
        /// <summary>Days since 0001-01-01 in the device's local calendar.</summary>
        int Today { get; }
    }

    public sealed class LocalCalendarClock : IEngagementClock
    {
        private readonly Func<DateTime> _localNow;

        public LocalCalendarClock(Func<DateTime> localNow = null)
        {
            _localNow = localNow ?? (() => DateTime.Now);
        }

        public int Today => DayNumber(_localNow());

        public static int DayNumber(DateTime local) => (int)(local.Date.Ticks / TimeSpan.TicksPerDay);
    }

    /// <summary>Persisted engagement state. Small and serialisable; the shell stores it.</summary>
    [Serializable]
    public sealed class EngagementState
    {
        /// <summary>Unused pulls, 0..<see cref="DailyPulls.MaxAccumulated"/>.</summary>
        public int pullsAvailable;

        /// <summary>Day of the last accrual; -1 before the first launch.</summary>
        public int lastAccrualDay = -1;

        /// <summary>Day the capture counter belongs to.</summary>
        public int captureDay = -1;

        public int capturesToday;
    }
}
