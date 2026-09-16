using System;
using Holostudio.App.AR;
using Holostudio.App.Analytics;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Binds the AR session to the funnel and the technical events (09 §9.1). The AR layer knows nothing about
    /// analytics; the shell joins them, as it does for presentation and capture.
    ///
    /// <c>ar_plane_found</c> is reported once per session start — it answers how long the user waited for the first
    /// plane (05 §5.3), not how many planes the room has.
    /// </summary>
    public sealed class ArAnalyticsBridge : IDisposable
    {
        private readonly IArSession _session;
        private readonly FunnelAnalytics _funnel;
        private readonly AnalyticsService _analytics;
        private bool _planeReported;

        public ArAnalyticsBridge(IArSession session, FunnelAnalytics funnel, AnalyticsService analytics)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _funnel = funnel ?? throw new ArgumentNullException(nameof(funnel));
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));

            _session.PlaneFound += OnPlaneFound;
            _session.StateChanged += OnStateChanged;
        }

        public void Dispose()
        {
            _session.PlaneFound -= OnPlaneFound;
            _session.StateChanged -= OnStateChanged;
        }

        /// <summary>Call when an avatar is placed; the funnel decides whether it is the first on this install.</summary>
        public void OnPlaced() => _funnel.FirstPlacement();

        private void OnPlaneFound(ArPlane plane)
        {
            if (_planeReported) return;
            _planeReported = true;
            _funnel.ArPlaneFound();
        }

        private void OnStateChanged(ArSessionState state)
        {
            if (state == ArSessionState.TrackingLost) _analytics.Track(AnalyticsSchema.ArTrackingLost);
            if (state == ArSessionState.Idle) _planeReported = false; // a new session start measures the wait again
        }
    }
}
