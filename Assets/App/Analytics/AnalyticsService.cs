using System;
using System.Collections.Generic;

namespace Holostudio.App.Analytics
{
    /// <summary>Carried on every event (09 §9.3). The account id is the only identifier of a person, and it may be absent.</summary>
    public sealed class AnalyticsContext
    {
        public AnalyticsContext(string deviceTier, string appVersion, string catalogVersion, string deviceModel, string accountId = null)
        {
            DeviceTier = deviceTier ?? "unknown";
            AppVersion = appVersion ?? "unknown";
            CatalogVersion = catalogVersion ?? "unknown";
            DeviceModel = deviceModel ?? "unknown";
            AccountId = accountId;
        }

        public string DeviceTier { get; }
        public string AppVersion { get; }
        public string CatalogVersion { get; }
        public string DeviceModel { get; }
        public string AccountId { get; }
    }

    /// <summary>An event as it leaves the service: schema-checked properties plus the context current at tracking time.</summary>
    public sealed class AnalyticsEnvelope
    {
        public AnalyticsEnvelope(string name, DateTimeOffset timestamp, IReadOnlyDictionary<string, object> properties, AnalyticsContext context)
        {
            Name = name;
            Timestamp = timestamp;
            Properties = properties;
            Context = context;
        }

        public string Name { get; }
        public DateTimeOffset Timestamp { get; }
        public IReadOnlyDictionary<string, object> Properties { get; }
        public AnalyticsContext Context { get; }
    }

    /// <summary>Delivery to an analytics backend. The SDK adapter is an external integration (S5).</summary>
    public interface IAnalyticsSink
    {
        void Send(IReadOnlyList<AnalyticsEnvelope> batch);
    }

    /// <summary>
    /// Records product events. Analytics failure never affects application behaviour (I7): <see cref="Track"/> and
    /// <see cref="Flush"/> never throw, the queue is bounded, a failing sink loses at most the batch it failed on.
    /// </summary>
    public sealed class AnalyticsService
    {
        public const int DefaultCapacity = 500;

        private readonly IAnalyticsSink _sink;
        private readonly Func<DateTimeOffset> _clock;
        private readonly int _capacity;
        private readonly Queue<AnalyticsEnvelope> _queue = new Queue<AnalyticsEnvelope>();
        private readonly HashSet<string> _reportedProblems = new HashSet<string>();

        public AnalyticsService(IAnalyticsSink sink, AnalyticsContext context, Func<DateTimeOffset> clock = null,
            int capacity = DefaultCapacity, Action<string> diagnostics = null)
        {
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
            Context = context ?? throw new ArgumentNullException(nameof(context));
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
            _capacity = Math.Max(1, capacity);
            Diagnostics = diagnostics ?? (_ => { });
        }

        /// <summary>Replaced when tier, catalog version or account change; applies to events tracked afterwards.</summary>
        public AnalyticsContext Context { get; set; }

        public int Pending => _queue.Count;
        public int Dropped { get; private set; }
        public int FailedSends { get; private set; }

        private Action<string> Diagnostics { get; }

        public void Track(string eventName, params (string Name, object Value)[] properties)
        {
            try
            {
                if (!AnalyticsSchema.IsDefined(eventName))
                {
                    ReportOnce("unknown_event:" + eventName);
                    return;
                }

                var accepted = new Dictionary<string, object>(StringComparer.Ordinal);
                if (properties != null)
                {
                    foreach (var (name, value) in properties)
                    {
                        if (!AnalyticsSchema.TryGetProperty(eventName, name, out var type))
                        {
                            ReportOnce($"undeclared_property:{eventName}.{name}");
                            continue;
                        }

                        if (!TryCoerce(value, type, out var coerced))
                        {
                            ReportOnce($"wrong_type:{eventName}.{name}");
                            continue;
                        }

                        accepted[name] = coerced;
                    }
                }

                if (_queue.Count >= _capacity)
                {
                    _queue.Dequeue();
                    Dropped++;
                }

                _queue.Enqueue(new AnalyticsEnvelope(eventName, _clock(), accepted, Context));
            }
            catch (Exception e)
            {
                ReportOnce("track_failed:" + e.GetType().Name);
            }
        }

        /// <summary>Sends everything pending as one batch. On sink failure the batch is discarded, never retried in a loop.</summary>
        public void Flush()
        {
            if (_queue.Count == 0) return;
            var batch = _queue.ToArray();
            _queue.Clear();
            try
            {
                _sink.Send(batch);
            }
            catch (Exception e)
            {
                FailedSends++;
                Dropped += batch.Length;
                ReportOnce("sink_failed:" + e.GetType().Name);
            }
        }

        private void ReportOnce(string problem)
        {
            if (!_reportedProblems.Add(problem)) return;
            try
            {
                Diagnostics(problem);
            }
            catch
            {
                // A failing diagnostics callback must not break analytics isolation either.
            }
        }

        private static bool TryCoerce(object value, PropertyType type, out object coerced)
        {
            coerced = null;
            switch (type)
            {
                case PropertyType.String when value is string s:
                    coerced = s;
                    return true;
                case PropertyType.Boolean when value is bool b:
                    coerced = b;
                    return true;
                case PropertyType.Integer when value is int || value is long || value is short:
                    coerced = Convert.ToInt64(value);
                    return true;
                case PropertyType.Number when value is int || value is long || value is float || value is double:
                    var number = Convert.ToDouble(value);
                    if (double.IsNaN(number) || double.IsInfinity(number)) return false;
                    coerced = number;
                    return true;
                default:
                    return false;
            }
        }
    }
}
