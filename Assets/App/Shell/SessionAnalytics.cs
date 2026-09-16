using System;
using Holostudio.App.Analytics;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Session and AR-session events (09 §9.1 Engagement). Durations are measured, not guessed: a session that is never
    /// ended reports nothing rather than a made-up length.
    /// </summary>
    public sealed class SessionAnalytics
    {
        private readonly AnalyticsService _analytics;
        private readonly Func<DateTimeOffset> _clock;
        private DateTimeOffset? _sessionStarted;
        private DateTimeOffset? _arStarted;

        public SessionAnalytics(AnalyticsService analytics, Func<DateTimeOffset> clock = null)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        public bool SessionRunning => _sessionStarted.HasValue;
        public bool ArSessionRunning => _arStarted.HasValue;

        /// <summary>Foreground start. Calling it twice without an end is ignored.</summary>
        public void BeginSession()
        {
            if (_sessionStarted.HasValue) return;
            _sessionStarted = _clock();
            _analytics.Track(AnalyticsSchema.SessionStart);
        }

        /// <summary>Backgrounding or quit. Ends a running AR session first, so its duration is never lost.</summary>
        public void EndSession()
        {
            if (!_sessionStarted.HasValue) return;
            EndArSession();
            _analytics.Track(AnalyticsSchema.SessionEnd, ("duration_s", Seconds(_sessionStarted.Value)));
            _sessionStarted = null;
        }

        /// <summary>The camera is running and an avatar is placed; the part of the session H2 is measured over.</summary>
        public void BeginArSession()
        {
            if (_arStarted.HasValue) return;
            _arStarted = _clock();
        }

        public void EndArSession()
        {
            if (!_arStarted.HasValue) return;
            _analytics.Track(AnalyticsSchema.ArSessionDuration, ("duration_s", Seconds(_arStarted.Value)));
            _arStarted = null;
        }

        private double Seconds(DateTimeOffset since) => Math.Max(0d, (_clock() - since).TotalSeconds);
    }
}
