using System;
using Holostudio.App.Analytics;
using Holostudio.Avatar.Core;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// What the user chose to look at (09 §9.1 Engagement): character, outfit and pose switches, and weather presets.
    /// Switches are derived from the avatar reference rather than reported by each call site, so a caller cannot send
    /// the wrong one or forget it.
    /// </summary>
    public sealed class ContentSelectionAnalytics
    {
        private readonly AnalyticsService _analytics;

        public ContentSelectionAnalytics(AnalyticsService analytics)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
        }

        /// <summary>
        /// Call with the reference before and after a change. A changed character reports only
        /// <c>character_switched</c>: its outfit and pose belong to the new character, and reporting all three would
        /// count one action three times.
        /// </summary>
        public void OnReferenceApplied(AvatarReference before, AvatarReference after)
        {
            if (before == null || after == null) return; // the first build is a placement, not a switch

            if (before.Character != after.Character)
            {
                _analytics.Track(AnalyticsSchema.CharacterSwitched);
                return;
            }

            if (before.Outfit != after.Outfit) _analytics.Track(AnalyticsSchema.OutfitSwitched);
            if (before.Pose != after.Pose) _analytics.Track(AnalyticsSchema.PoseSwitched);
        }

        /// <summary>A weather preset was applied. The preset id is the signal: weather is the share driver (08 §8.3).</summary>
        public void OnWeatherApplied(string presetId) =>
            _analytics.Track(AnalyticsSchema.WeatherApplied, ("preset", string.IsNullOrEmpty(presetId) ? "unknown" : presetId));
    }
}
