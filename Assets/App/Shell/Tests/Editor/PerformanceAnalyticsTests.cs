using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1 Technical: fps_sample per minute with percentiles (decision 0009), thermal_state on change only.
    // 10 §10.2 needs the minute index to report frame time at minute 1, 5 and 15.
    public sealed class PerformanceAnalyticsTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private PerformanceAnalytics _performance;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"), capacity: 10000);
            _performance = new PerformanceAnalytics(_analytics);
        }

        private IReadOnlyList<AnalyticsEnvelope> Flush()
        {
            _analytics.Flush();
            return _sink.Sent;
        }

        private void RunSeconds(double seconds, double frameSeconds, float thermal = 0f)
        {
            for (var t = 0d; t < seconds; t += frameSeconds) _performance.Tick(frameSeconds, thermal);
        }

        [Test]
        public void One_sample_per_minute_carries_the_minute_index()
        {
            RunSeconds(180, 1d / 30d);

            var samples = Flush().Where(e => e.Name == "fps_sample").ToList();
            Assert.AreEqual(3, samples.Count);
            CollectionAssert.AreEqual(new[] { 1L, 2L, 3L }, samples.Select(s => s.Properties["minute"]));
        }

        [Test]
        public void Percentiles_describe_the_frames_of_that_minute()
        {
            // 55 s of steady 30 fps (1650 frames), then 50 stalls of 100 ms — together exactly one minute.
            // The stalls are 2.9% of the frames, so they show at p99 but not at p50: a tail below 1% of frames is
            // invisible to the 99th percentile by definition, which is what the first version of this test got wrong.
            RunSeconds(55, 1d / 30d);
            for (var i = 0; i < 50; i++) _performance.Tick(0.1d, 0f);

            var sample = Flush().Single(e => e.Name == "fps_sample");
            Assert.AreEqual(33.3d, (double)sample.Properties["frame_ms_p50"], 0.5);
            Assert.GreaterOrEqual((double)sample.Properties["frame_ms_p99"], 100d);
            Assert.GreaterOrEqual((double)sample.Properties["frame_ms_p90"], (double)sample.Properties["frame_ms_p50"]);
        }

        [Test]
        public void Nothing_is_reported_before_a_full_minute_and_flush_sends_the_remainder()
        {
            RunSeconds(30, 1d / 60d);
            CollectionAssert.IsEmpty(Flush().Where(e => e.Name == "fps_sample"));

            _performance.Flush();
            Assert.AreEqual(1, Flush().Count(e => e.Name == "fps_sample"), "a short session still reports what it saw");
        }

        [Test]
        public void Thermal_state_is_reported_only_when_it_changes()
        {
            RunSeconds(10, 1d / 30d, thermal: 0.1f);   // nominal, the starting state
            RunSeconds(10, 1d / 30d, thermal: 0.6f);   // serious
            RunSeconds(10, 1d / 30d, thermal: 0.6f);   // unchanged
            RunSeconds(10, 1d / 30d, thermal: 0.9f);   // critical
            RunSeconds(10, 1d / 30d, thermal: 0.0f);   // back to nominal

            var states = Flush().Where(e => e.Name == "thermal_state").Select(e => (string)e.Properties["state"]).ToList();
            CollectionAssert.AreEqual(new[] { "serious", "critical", "nominal" }, states);
        }

        [TestCase(0f, "nominal")]
        [TestCase(0.24f, "nominal")]
        [TestCase(0.25f, "fair")]
        [TestCase(0.54f, "fair")]
        [TestCase(0.55f, "serious")]
        [TestCase(0.84f, "serious")]
        [TestCase(0.85f, "critical")]
        [TestCase(1f, "critical")]
        public void Thermal_buckets_follow_the_degradation_steps(float level, string expected)
        {
            Assert.AreEqual(expected, PerformanceAnalytics.Bucket(level));
        }

        [Test]
        public void Samples_per_minute_are_bounded()
        {
            for (var i = 0; i < PerformanceAnalytics.MaxSamplesPerMinute + 500; i++) _performance.Tick(0.0001d, 0f);
            _performance.Flush();

            Assert.AreEqual(1, Flush().Count(e => e.Name == "fps_sample"), "the buffer is capped, not grown without bound");
        }

        [Test]
        public void A_frozen_frame_time_never_produces_a_broken_sample()
        {
            _performance.Tick(0d, 0f);
            _performance.Tick(double.PositiveInfinity, 0f);
            _performance.Flush();

            CollectionAssert.IsEmpty(Flush().Where(e => e.Name == "fps_sample"), "no usable frames, no sample");
        }

        [Test]
        public void Percentile_helper_uses_nearest_rank()
        {
            var sorted = new List<double> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

            Assert.AreEqual(5d, PerformanceAnalytics.Percentile(sorted, 0.5));
            Assert.AreEqual(9d, PerformanceAnalytics.Percentile(sorted, 0.9));
            Assert.AreEqual(10d, PerformanceAnalytics.Percentile(sorted, 0.99));
            Assert.AreEqual(0d, PerformanceAnalytics.Percentile(new List<double>(), 0.5));
        }
    }
}
