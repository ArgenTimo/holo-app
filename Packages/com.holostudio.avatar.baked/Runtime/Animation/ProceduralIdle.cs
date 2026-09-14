using UnityEngine;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// Procedural idle layers applied on top of the baked pose each frame (03 §3.6): breathing, slow weight shift and an
    /// occasional low-amplitude head turn. Deterministic for a seed so it can be tested.
    /// </summary>
    internal sealed class ProceduralIdle
    {
        private readonly IdleSettings _settings;
        private readonly System.Random _random;
        private float _time;
        private float _nextTurnAt;
        private float _turnStartedAt = float.NegativeInfinity;
        private float _turnFrom;
        private float _turnTo;

        public ProceduralIdle(IdleSettings settings, int seed)
        {
            _settings = settings;
            _random = new System.Random(seed);
            _nextTurnAt = Range(settings.headTurnIntervalSeconds);
        }

        /// <summary>Spine and chest pitch offset in degrees.</summary>
        public float Breathing { get; private set; }

        /// <summary>Hips roll offset in degrees.</summary>
        public float WeightShift { get; private set; }

        /// <summary>Head yaw offset in degrees.</summary>
        public float HeadYaw { get; private set; }

        public void Tick(float deltaTime)
        {
            _time += Mathf.Max(0f, deltaTime);
            Breathing = _settings.breathingDegrees * Mathf.Sin(_time * 2f * Mathf.PI / _settings.breathingPeriod);
            WeightShift = _settings.weightShiftDegrees * Mathf.Sin(_time * 2f * Mathf.PI / _settings.weightShiftPeriod + 0.7f);

            if (_time >= _nextTurnAt)
            {
                _turnFrom = HeadYaw;
                _turnTo = _turnFrom > 0f ? -Range(0.3f, 1f) * _settings.headTurnDegrees : Range(0.3f, 1f) * _settings.headTurnDegrees;
                if (_random.NextDouble() < 0.35) _turnTo = 0f; // sometimes return to centre
                _turnStartedAt = _time;
                _nextTurnAt = _time + _settings.headTurnSeconds + Range(_settings.headTurnIntervalSeconds);
            }

            var t = Mathf.Clamp01((_time - _turnStartedAt) / _settings.headTurnSeconds);
            HeadYaw = Mathf.Lerp(_turnFrom, _turnTo, t * t * (3f - 2f * t));
        }

        private float Range(Vector2 range) => Range(range.x, range.y);

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)_random.NextDouble());
    }

    /// <summary>Blink timing: open for a random interval, closed for a short fixed time (03 §3.7).</summary>
    internal sealed class BlinkClock
    {
        private readonly BlinkSettings _settings;
        private readonly System.Random _random;
        private float _untilChange;

        public BlinkClock(BlinkSettings settings, int seed)
        {
            _settings = settings;
            _random = new System.Random(seed);
            _untilChange = NextOpenInterval();
        }

        public bool EyesClosed { get; private set; }

        /// <summary>Returns true when the eye state changed this tick.</summary>
        public bool Tick(float deltaTime)
        {
            _untilChange -= Mathf.Max(0f, deltaTime);
            if (_untilChange > 0f) return false;

            EyesClosed = !EyesClosed;
            _untilChange = EyesClosed ? _settings.closedSeconds : NextOpenInterval();
            return true;
        }

        private float NextOpenInterval() =>
            Mathf.Lerp(_settings.intervalSeconds.x, _settings.intervalSeconds.y, (float)_random.NextDouble());
    }
}
