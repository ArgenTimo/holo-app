using System;
using Holostudio.App.Analytics;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// The entry funnel (09 §9.1): from launch to the first photo. The whole funnel lives in one place, including the
    /// two steps the AR layer will report in S3 (<see cref="ArPlaneFound"/>, <see cref="FirstPlacement"/>), so it is not
    /// split across classes later.
    ///
    /// The funnel answers "install → first placement → first photo" (09 §9.2), so its once-per-install steps are sent
    /// once and recorded in <see cref="FunnelMilestones"/> with the rest of the app state.
    /// </summary>
    public sealed class FunnelAnalytics
    {
        private readonly AnalyticsService _analytics;
        private readonly FunnelMilestones _milestones;
        private readonly Func<DateTimeOffset> _clock;
        private readonly DateTimeOffset _launchedAt;

        public FunnelAnalytics(AnalyticsService analytics, FunnelMilestones milestones, Func<DateTimeOffset> clock = null)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
            _milestones = milestones ?? throw new ArgumentNullException(nameof(milestones));
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
            _launchedAt = _clock();
        }

        /// <summary>Every launch, including returns from the background.</summary>
        public void AppOpen() => _analytics.Track(AnalyticsSchema.AppOpen);

        /// <summary>One event per onboarding screen reached, by index (09 §9.1).</summary>
        public void OnboardingStep(int index) => _analytics.Track(AnalyticsSchema.OnboardingStep, ("index", index));

        /// <summary>The camera permission dialog's outcome: granted, denied, or dismissed without an answer.</summary>
        public void CameraPermission(string result) =>
            _analytics.Track(AnalyticsSchema.CameraPermission, ("result", string.IsNullOrEmpty(result) ? "unknown" : result));

        /// <summary>
        /// The first floor plane of this launch, timed from construction. Launch to first placement under 60 s is a
        /// tracked target (05 §5.3), so the measurement starts when the app does, not when AR does.
        /// </summary>
        public void ArPlaneFound() => _analytics.Track(AnalyticsSchema.ArPlaneFound, ("ms_since_launch", MsSinceLaunch()));

        /// <summary>
        /// The first avatar placed on this install, carrying the wait that produced it.
        ///
        /// The target of 05 §5.3 and 08 §8.7 is launch to first *placement*, and the app is the only place that knows
        /// it exactly. Leaving the number out would make the headline metric a subtraction downstream between this
        /// event and an <c>app_open</c> — and <c>app_open</c> fires on every return from the background while this
        /// fires once per install, so there would be no telling which launch to subtract.
        /// </summary>
        public void FirstPlacement()
        {
            if (_milestones.TryMark(ref _milestones.firstPlacementSent))
                _analytics.Track(AnalyticsSchema.FirstPlacement, ("ms_since_launch", MsSinceLaunch()));
        }

        /// <summary>Account creation, which onboarding deliberately leaves until after the AR moment (08 §8.7).</summary>
        public void AccountCreated()
        {
            if (_milestones.TryMark(ref _milestones.accountCreatedSent)) _analytics.Track(AnalyticsSchema.AccountCreated);
        }

        /// <summary>Restoring purchases, which works before any account linkage (07 §7.1).</summary>
        public void RestorePurchases() => _analytics.Track(AnalyticsSchema.RestorePurchases);

        /// <summary>One anchor for every "since launch" duration in the funnel, so two of them can never disagree.</summary>
        private long MsSinceLaunch() => (long)Math.Max(0d, (_clock() - _launchedAt).TotalMilliseconds);
    }
}
