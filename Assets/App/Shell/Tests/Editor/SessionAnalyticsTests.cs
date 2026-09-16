using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.Analytics;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    // 09 §9.1 Engagement: session_start, session_end(duration_s), ar_session_duration(duration_s).
    public sealed class SessionAnalyticsTests
    {
        private sealed class RecordingSink : IAnalyticsSink
        {
            public readonly List<AnalyticsEnvelope> Sent = new List<AnalyticsEnvelope>();
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch) => Sent.AddRange(batch);
        }

        private RecordingSink _sink;
        private AnalyticsService _analytics;
        private DateTimeOffset _now;
        private SessionAnalytics _session;

        [SetUp]
        public void SetUp()
        {
            _sink = new RecordingSink();
            _analytics = new AnalyticsService(_sink, new AnalyticsContext("mid", "0.1.0", "c1", "editor"));
            _now = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
            _session = new SessionAnalytics(_analytics, () => _now);
        }

        private IReadOnlyList<AnalyticsEnvelope> Flush()
        {
            _analytics.Flush();
            return _sink.Sent;
        }

        [Test]
        public void A_session_reports_its_measured_duration()
        {
            _session.BeginSession();
            _now = _now.AddSeconds(241.5);
            _session.EndSession();

            var sent = Flush();
            CollectionAssert.AreEqual(new[] { "session_start", "session_end" }, sent.Select(e => e.Name));
            Assert.AreEqual(241.5d, (double)sent[1].Properties["duration_s"], 1e-6);
        }

        [Test]
        public void Beginning_twice_or_ending_without_a_session_reports_nothing_extra()
        {
            _session.EndSession();
            _session.BeginSession();
            _session.BeginSession();
            _now = _now.AddSeconds(10);
            _session.EndSession();
            _session.EndSession();

            CollectionAssert.AreEqual(new[] { "session_start", "session_end" }, Flush().Select(e => e.Name));
        }

        [Test]
        public void An_ar_session_reports_separately_from_the_session()
        {
            _session.BeginSession();
            _now = _now.AddSeconds(5);
            _session.BeginArSession();
            _now = _now.AddSeconds(120);
            _session.EndArSession();
            _now = _now.AddSeconds(5);
            _session.EndSession();

            var sent = Flush();
            CollectionAssert.AreEqual(new[] { "session_start", "ar_session_duration", "session_end" }, sent.Select(e => e.Name));
            Assert.AreEqual(120d, (double)sent[1].Properties["duration_s"], 1e-6);
            Assert.AreEqual(130d, (double)sent[2].Properties["duration_s"], 1e-6);
        }

        [Test]
        public void Ending_the_session_closes_a_running_ar_session_first()
        {
            _session.BeginSession();
            _session.BeginArSession();
            _now = _now.AddSeconds(60);
            _session.EndSession();

            var sent = Flush();
            CollectionAssert.AreEqual(new[] { "session_start", "ar_session_duration", "session_end" }, sent.Select(e => e.Name));
            Assert.IsFalse(_session.ArSessionRunning);
            Assert.IsFalse(_session.SessionRunning);
        }

        [Test]
        public void An_unfinished_session_reports_no_duration_at_all()
        {
            _session.BeginSession();
            _now = _now.AddSeconds(900);

            CollectionAssert.AreEqual(new[] { "session_start" }, Flush().Select(e => e.Name));
        }
    }
}
