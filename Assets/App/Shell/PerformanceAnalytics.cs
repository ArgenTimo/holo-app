using System;
using System.Collections.Generic;
using Holostudio.App.Analytics;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Frame time and thermal reporting (09 §9.1 Technical). One <c>fps_sample</c> per minute of session with the
    /// minute index, which is what makes the "minute 1, 5 and 15" report in 10 §10.2 possible, and
    /// <c>thermal_state</c> only when the state changes, so a hot device does not flood the queue.
    /// </summary>
    public sealed class PerformanceAnalytics
    {
        /// <summary>Thermal buckets, mirroring what the platforms report.</summary>
        public const string Nominal = "nominal";
        public const string Fair = "fair";
        public const string Serious = "serious";
        public const string Critical = "critical";

        /// <summary>Upper bound on samples kept per minute; at 120 fps a minute is 7200 frames.</summary>
        public const int MaxSamplesPerMinute = 8000;

        private readonly AnalyticsService _analytics;
        private readonly List<double> _frameMs = new List<double>(MaxSamplesPerMinute);
        private double _minuteElapsed;
        private int _minute;
        private string _thermalState = Nominal;

        public PerformanceAnalytics(AnalyticsService analytics)
        {
            _analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
        }

        /// <summary>Minutes of session completed so far; the index carried by the next sample.</summary>
        public int Minute => _minute;

        public string ThermalState => _thermalState;

        /// <summary>Feed every frame: its duration in seconds and the current thermal level in [0, 1].</summary>
        public void Tick(double deltaSeconds, float thermalLevel)
        {
            if (deltaSeconds > 0 && !double.IsInfinity(deltaSeconds))
            {
                if (_frameMs.Count < MaxSamplesPerMinute) _frameMs.Add(deltaSeconds * 1000d);
                _minuteElapsed += deltaSeconds;
            }

            ReportThermal(thermalLevel);

            while (_minuteElapsed >= 60d)
            {
                _minuteElapsed -= 60d;
                _minute++;
                Flush();
            }
        }

        /// <summary>Sends the samples collected so far, if any. Called on the minute and when a session ends.</summary>
        public void Flush()
        {
            if (_frameMs.Count == 0) return;
            _frameMs.Sort();

            _analytics.Track(AnalyticsSchema.FpsSample,
                ("frame_ms_p50", Percentile(_frameMs, 0.50)),
                ("frame_ms_p90", Percentile(_frameMs, 0.90)),
                ("frame_ms_p99", Percentile(_frameMs, 0.99)),
                ("minute", _minute));
            _frameMs.Clear();
        }

        private void ReportThermal(float level)
        {
            var state = Bucket(level);
            if (state == _thermalState) return;
            _thermalState = state;
            _analytics.Track(AnalyticsSchema.ThermalState, ("state", state));
        }

        /// <summary>Thermal level to bucket. The thresholds are the degradation steps in 10 §10.2.</summary>
        public static string Bucket(float level)
        {
            if (level >= 0.85f) return Critical;
            if (level >= 0.55f) return Serious;
            if (level >= 0.25f) return Fair;
            return Nominal;
        }

        /// <summary>Nearest-rank percentile of a sorted list.</summary>
        public static double Percentile(IReadOnlyList<double> sorted, double fraction)
        {
            if (sorted.Count == 0) return 0d;
            var rank = (int)Math.Ceiling(fraction * sorted.Count) - 1;
            return sorted[Math.Min(sorted.Count - 1, Math.Max(0, rank))];
        }
    }
}
