using System;
using System.Collections.Generic;
using Holostudio.App.Analytics;
using Holostudio.Avatar.Presentation;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Binds presentation hooks to analytics (09 §9.1 Presentation group). <c>glitch_triggered</c> answers which glitch
    /// sources users meet, not how often rain hits a character, so it is sent at most once per input per interval
    /// (decision 0011). Mode changes are always sent; entering solid also sends <c>solid_mode_enabled</c> (H4).
    /// </summary>
    public sealed class PresentationAnalyticsBridge : IDisposable
    {
        public const double DefaultGlitchIntervalSeconds = 60;

        private readonly HologramPresenter _presenter;
        private readonly AnalyticsService _analytics;
        private readonly Func<DateTimeOffset> _clock;
        private readonly TimeSpan _glitchInterval;
        private readonly Dictionary<string, DateTimeOffset> _lastGlitch = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        public PresentationAnalyticsBridge(HologramPresenter presenter, AnalyticsService analytics,
            Func<DateTimeOffset> clock = null, double glitchIntervalSeconds = DefaultGlitchIntervalSeconds)
        {
            _presenter = presenter != null ? presenter : throw new ArgumentNullException(nameof(presenter));
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
            _glitchInterval = TimeSpan.FromSeconds(Math.Max(0, glitchIntervalSeconds));

            _presenter.GlitchBurst += OnGlitchBurst;
            _presenter.ModeChanged += OnModeChanged;
        }

        public void Dispose()
        {
            if (_presenter == null) return;
            _presenter.GlitchBurst -= OnGlitchBurst;
            _presenter.ModeChanged -= OnModeChanged;
        }

        private void OnGlitchBurst(float intensity, string input)
        {
            var now = _clock();
            if (_lastGlitch.TryGetValue(input, out var last) && now - last < _glitchInterval) return;
            _lastGlitch[input] = now;
            _analytics.Track(AnalyticsSchema.GlitchTriggered, ("input", input));
        }

        private void OnModeChanged(PresentationMode mode)
        {
            var name = mode == PresentationMode.Solid ? "solid" : "hologram";
            _analytics.Track(AnalyticsSchema.PresentationModeChanged, ("mode", name));
            if (mode == PresentationMode.Solid) _analytics.Track(AnalyticsSchema.SolidModeEnabled);
        }
    }
}
