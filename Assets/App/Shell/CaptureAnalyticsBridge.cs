using System;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Reports capture and sharing (09 §9.1 Virality and entry funnel). Capture itself knows nothing about analytics;
    /// the shell binds the two. Photos are never described beyond whether they carried a watermark.
    /// </summary>
    public sealed class CaptureAnalyticsBridge
    {
        private readonly AnalyticsService _analytics;
        private readonly FunnelMilestones _milestones;

        public CaptureAnalyticsBridge(AnalyticsService analytics, FunnelMilestones milestones)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
            _milestones = milestones ?? throw new ArgumentNullException(nameof(milestones));
        }

        /// <summary>Call with the outcome of every capture attempt, allowed or not.</summary>
        public void OnCaptured(CaptureOutcome outcome)
        {
            if (outcome == null) return;

            if (outcome.Status == CaptureStatus.DailyLimitReached)
            {
                _analytics.Track(AnalyticsSchema.WatermarkLimitHit);
                return;
            }

            if (outcome.Status != CaptureStatus.Captured) return;

            if (_milestones.TryMark(ref _milestones.firstPhotoSent)) _analytics.Track(AnalyticsSchema.FirstPhoto);
            _analytics.Track(AnalyticsSchema.PhotoExported, ("watermarked", outcome.Watermarked));
        }

        /// <summary>Call when the share sheet is opened. <paramref name="type"/> is how it was shared, not to whom.</summary>
        public void OnShared(string type) => _analytics.Track(AnalyticsSchema.ShareInitiated, ("type", type ?? "system_sheet"));
    }
}
