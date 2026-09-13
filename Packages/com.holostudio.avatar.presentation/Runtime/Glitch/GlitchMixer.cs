using System;
using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>One mixed frame: what the shader and the sound hooks need.</summary>
    public sealed class GlitchFrame
    {
        public readonly Vector4[] Points = new Vector4[SpatialMask.MaxPoints];
        public readonly float[] Weights = new float[SpatialMask.MaxPoints];

        /// <summary>Whole-model intensity: idle flicker, held events, sustained (04 §4.3).</summary>
        public float Global;

        /// <summary>Raw sustained level (thermal) after the follow; drives the colour shift.</summary>
        public float Sustained;

        /// <summary>Number of valid entries in <see cref="Points"/> and <see cref="Weights"/>.</summary>
        public int PointCount;

        /// <summary>1 while a dropout collapses alpha, otherwise 0.</summary>
        public float Dropout;

        /// <summary>Highest intensity anywhere on the model this frame.</summary>
        public float Peak;

        public void Clear()
        {
            Global = 0f;
            Sustained = 0f;
            PointCount = 0;
            Dropout = 0f;
            Peak = 0f;
            for (var i = 0; i < SpatialMask.MaxPoints; i++)
            {
                Points[i] = Vector4.zero;
                Weights[i] = 0f;
            }
        }
    }

    /// <summary>
    /// Combines glitch inputs into one frame (04 §4.3). Owns every envelope; producers report raw impulses and levels.
    /// Deterministic for a given sequence of calls and seed. In <see cref="PresentationMode.Solid"/> every input is ignored.
    /// </summary>
    public sealed class GlitchMixer
    {
        private sealed class Pulse
        {
            public float Age;
            public float Strength;
            public bool HasPoint;
            public Vector3 Point;
            public float Radius;
        }

        private sealed class InputState
        {
            public GlitchInputDefinition Definition;
            public readonly List<Pulse> Pulses = new List<Pulse>();
            public bool HeldActive;
            public float HeldLevel;
            public float HeldSinceStart = float.PositiveInfinity;
            public float HeldSinceEnd = float.PositiveInfinity;
            public float FollowValue;
            public float LastBurst = float.NegativeInfinity;
            public float CurrentLevel;
        }

        private readonly PresentationConfig _config;
        private readonly Dictionary<string, InputState> _inputs = new Dictionary<string, InputState>(StringComparer.Ordinal);
        private readonly List<(float Weight, Vector4 Point)> _candidates = new List<(float, Vector4)>();
        private readonly System.Random _random;
        private PresentationMode _mode;
        private float _time;
        private float _dropoutRemaining;
        private float _sinceDropout = float.PositiveInfinity;

        public GlitchMixer(PresentationConfig config, int seed = 0)
        {
            _config = config != null ? config : throw new ArgumentNullException(nameof(config));
            _random = new System.Random(seed);
            foreach (var definition in config.inputs)
            {
                if (string.IsNullOrEmpty(definition.id) || _inputs.ContainsKey(definition.id))
                    throw new ArgumentException($"glitch input '{definition.id}' is empty or defined twice", nameof(config));
                _inputs.Add(definition.id, new InputState { Definition = definition });
            }

            _mode = config.defaultMode;
        }

        /// <summary>Raised when an event input starts a burst: (intensity, input id). Rate-limited per input.</summary>
        public event Action<float, string> GlitchBurst;

        /// <summary>Raised when a dropout starts: duration in seconds.</summary>
        public event Action<float> Dropout;

        public GlitchFrame Frame { get; } = new GlitchFrame();

        public PresentationMode Mode
        {
            get => _mode;
            set
            {
                if (_mode == value) return;
                _mode = value;
                Reset();
            }
        }

        /// <summary>Envelope-shaped level of one input in [0, 1] after the last <see cref="Tick"/>.</summary>
        public float Level(string inputId) => Require(inputId).CurrentLevel;

        /// <summary>Reports an impulse on a non-spatial instant input.</summary>
        public void Impulse(string inputId, float strength)
        {
            var state = Require(inputId);
            if (state.Definition.spatial)
                throw new ArgumentException($"input '{inputId}' is spatial; report a point", nameof(inputId));
            AddPulse(state, strength, false, default, 0f);
        }

        /// <summary>Reports an impulse on a spatial instant input at a point in avatar object space (metres).</summary>
        public void Impulse(string inputId, float strength, Vector3 objectPoint, float radius)
        {
            var state = Require(inputId);
            if (!state.Definition.spatial)
                throw new ArgumentException($"input '{inputId}' is not spatial", nameof(inputId));
            AddPulse(state, strength, true, objectPoint, radius);
        }

        /// <summary>Sets a held input. A level of 0 or <paramref name="active"/> false releases it.</summary>
        public void SetHeld(string inputId, bool active, float level = 1f)
        {
            var state = Require(inputId);
            if (state.Definition.inputClass != GlitchInputClass.Held)
                throw new ArgumentException($"input '{inputId}' is {state.Definition.inputClass}, not Held", nameof(inputId));
            if (_mode == PresentationMode.Solid) return;

            level = Mathf.Clamp01(level);
            var nowActive = active && level > 0f;
            state.HeldLevel = nowActive ? level : state.HeldLevel;
            if (state.Definition.sustained)
            {
                state.HeldActive = nowActive;
                if (!nowActive) state.HeldLevel = 0f;
                return;
            }

            if (nowActive && !state.HeldActive)
            {
                state.HeldActive = true;
                state.HeldSinceStart = 0f;
                state.HeldSinceEnd = float.PositiveInfinity;
                Burst(state, _config.heldEnvelope.startPeak * level * _config.eventWeight);
            }
            else if (!nowActive && state.HeldActive)
            {
                state.HeldActive = false;
                state.HeldSinceEnd = 0f;
                Burst(state, _config.heldEnvelope.endPeak * state.HeldLevel * _config.eventWeight);
            }
        }

        /// <summary>Advances envelopes by <paramref name="deltaTime"/> seconds and recomputes <see cref="Frame"/>.</summary>
        public void Tick(float deltaTime)
        {
            deltaTime = Mathf.Max(0f, deltaTime);
            _time += deltaTime;
            var frame = Frame;
            frame.Clear();
            if (_mode == PresentationMode.Solid) return;

            var instant = _config.instantEnvelope;
            var held = _config.heldEnvelope;
            float nonSpatialEvents = 0f, sustained = 0f, baseline = 0f;
            _candidates.Clear();

            foreach (var state in _inputs.Values)
            {
                var definition = state.Definition;
                var level = 0f;
                switch (definition.inputClass)
                {
                    case GlitchInputClass.Baseline:
                        level = _config.idleFlickerLevel * IdleNoise(_time * _config.idleFlickerFrequency);
                        baseline = Mathf.Max(baseline, level);
                        break;

                    case GlitchInputClass.Instant:
                        for (var i = state.Pulses.Count - 1; i >= 0; i--)
                        {
                            var pulse = state.Pulses[i];
                            pulse.Age += deltaTime;
                            if (pulse.Age >= instant.Total)
                            {
                                state.Pulses.RemoveAt(i);
                                continue;
                            }

                            var value = pulse.Strength * instant.Evaluate(pulse.Age);
                            level = Mathf.Max(level, value);
                            if (pulse.HasPoint)
                                _candidates.Add((value * _config.eventWeight, new Vector4(pulse.Point.x, pulse.Point.y, pulse.Point.z, pulse.Radius)));
                        }

                        if (!definition.spatial) nonSpatialEvents = Mathf.Max(nonSpatialEvents, level);
                        break;

                    case GlitchInputClass.Held when definition.sustained:
                        var target = state.HeldActive ? state.HeldLevel : 0f;
                        var tau = target > state.FollowValue ? _config.sustainedFollow.riseSeconds : _config.sustainedFollow.fallSeconds;
                        state.FollowValue += (target - state.FollowValue) * (1f - Mathf.Exp(-deltaTime / tau));
                        level = state.FollowValue;
                        sustained = Mathf.Max(sustained, level);
                        break;

                    case GlitchInputClass.Held:
                        state.HeldSinceStart += deltaTime;
                        state.HeldSinceEnd += deltaTime;
                        if (state.HeldActive)
                            level = state.HeldLevel * Mathf.Max(held.plateau, held.startPeak * instant.Evaluate(state.HeldSinceStart));
                        else
                            level = state.HeldLevel * held.endPeak * instant.Evaluate(state.HeldSinceEnd);
                        nonSpatialEvents = Mathf.Max(nonSpatialEvents, level);
                        break;
                }

                state.CurrentLevel = Mathf.Clamp01(level);
            }

            frame.Sustained = sustained;
            frame.Global = Mathf.Clamp01(baseline + nonSpatialEvents * _config.eventWeight + sustained * _config.sustainedWeight);

            // Keep the strongest points; the shader takes the max over them, so simultaneous hits never compound.
            _candidates.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            var maxWeight = 0f;
            for (var i = 0; i < _candidates.Count && frame.PointCount < SpatialMask.MaxPoints; i++)
            {
                if (_candidates[i].Weight <= 0f) break;
                frame.Points[frame.PointCount] = _candidates[i].Point;
                frame.Weights[frame.PointCount] = _candidates[i].Weight;
                maxWeight = Mathf.Max(maxWeight, _candidates[i].Weight);
                frame.PointCount++;
            }

            frame.Peak = Mathf.Clamp01(frame.Global + maxWeight);
            UpdateDropout(deltaTime, frame);
        }

        private void UpdateDropout(float deltaTime, GlitchFrame frame)
        {
            var settings = _config.dropout;
            _sinceDropout += deltaTime;
            if (_dropoutRemaining > 0f)
            {
                _dropoutRemaining -= deltaTime;
                frame.Dropout = _dropoutRemaining > 0f ? 1f : 0f;
                return;
            }

            if (!_config.components.dropout || frame.Peak < settings.threshold || _sinceDropout < settings.cooldown) return;

            var probability = 1f - Mathf.Exp(-settings.ratePerSecond * deltaTime);
            if (_random.NextDouble() >= probability) return;

            var duration = Mathf.Lerp(settings.minDuration, settings.maxDuration, (float)_random.NextDouble());
            _dropoutRemaining = duration;
            _sinceDropout = 0f;
            frame.Dropout = 1f;
            Dropout?.Invoke(duration);
        }

        private void AddPulse(InputState state, float strength, bool hasPoint, Vector3 point, float radius)
        {
            if (state.Definition.inputClass != GlitchInputClass.Instant)
                throw new ArgumentException($"input '{state.Definition.id}' is {state.Definition.inputClass}, not Instant");
            if (_mode == PresentationMode.Solid) return;

            strength = Mathf.Clamp01(strength);
            if (strength <= 0f) return;
            state.Pulses.Add(new Pulse { Strength = strength, HasPoint = hasPoint, Point = point, Radius = Mathf.Max(0f, radius) });
            Burst(state, strength * _config.eventWeight);
        }

        private void Burst(InputState state, float intensity)
        {
            if (_time - state.LastBurst < _config.burstCooldown) return;
            state.LastBurst = _time;
            GlitchBurst?.Invoke(Mathf.Clamp01(intensity), state.Definition.id);
        }

        private void Reset()
        {
            foreach (var state in _inputs.Values)
            {
                state.Pulses.Clear();
                state.HeldActive = false;
                state.HeldLevel = 0f;
                state.HeldSinceStart = float.PositiveInfinity;
                state.HeldSinceEnd = float.PositiveInfinity;
                state.FollowValue = 0f;
                state.CurrentLevel = 0f;
            }

            _dropoutRemaining = 0f;
            Frame.Clear();
        }

        private InputState Require(string inputId)
        {
            if (inputId == null || !_inputs.TryGetValue(inputId, out var state))
                throw new ArgumentException($"glitch input '{inputId}' is not defined in the configuration", nameof(inputId));
            return state;
        }

        /// <summary>Smooth pseudo-noise in [0, 1] from a sum of incommensurate sines.</summary>
        private static float IdleNoise(float t) =>
            0.5f + 0.25f * Mathf.Sin(t * 6.2831f) + 0.15f * Mathf.Sin(t * 15.13f + 1.3f) + 0.1f * Mathf.Sin(t * 37.7f + 4.1f);
    }
}
