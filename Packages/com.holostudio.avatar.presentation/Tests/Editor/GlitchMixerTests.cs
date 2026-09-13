using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.Avatar.Presentation.Tests
{
    // T-PRE-1 each input fires independently; T-PRE-2 simultaneous inputs combine by max; T-PRE-3 solid ignores all.
    // 04 §4.3: classes, envelopes owned by the mixer, rule against noise.
    public sealed class GlitchMixerTests
    {
        private const float Dt = 1f / 60f;
        private PresentationConfig _config;
        private GlitchMixer _mixer;
        private readonly List<(float Intensity, string Input)> _bursts = new List<(float, string)>();

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<PresentationConfig>();
            _config.idleFlickerLevel = 0f; // isolate inputs; idle flicker has its own test
            _config.dropout.ratePerSecond = 0f;
            _mixer = new GlitchMixer(_config, seed: 7);
            _bursts.Clear();
            _mixer.GlitchBurst += (intensity, input) => _bursts.Add((intensity, input));
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        private void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += Dt) _mixer.Tick(Dt);
        }

        private float PeakOver(float seconds, System.Func<GlitchFrame, float> read)
        {
            var peak = 0f;
            for (var t = 0f; t < seconds; t += Dt)
            {
                _mixer.Tick(Dt);
                peak = Mathf.Max(peak, read(_mixer.Frame));
            }

            return peak;
        }

        private static readonly string[] AllInputs =
        {
            GlitchInputs.TouchProximity, GlitchInputs.ParticleIntersection, GlitchInputs.OutfitChange,
            GlitchInputs.Rebuild, GlitchInputs.Thermal, GlitchInputs.IdleFlicker, GlitchInputs.SceneIntersection,
        };

        private void AssertOnlyLevel(string active)
        {
            foreach (var input in AllInputs)
            {
                if (input == active) Assert.Greater(_mixer.Level(input), 0f, $"{input} should be active");
                else Assert.AreEqual(0f, _mixer.Level(input), $"{input} should be silent while only {active} fires");
            }
        }

        [Test]
        public void Default_config_defines_every_input_with_its_documented_class_and_spatial_flag()
        {
            var expected = new Dictionary<string, (GlitchInputClass Class, bool Spatial)>
            {
                [GlitchInputs.TouchProximity] = (GlitchInputClass.Instant, true),
                [GlitchInputs.ParticleIntersection] = (GlitchInputClass.Instant, true),
                [GlitchInputs.SceneIntersection] = (GlitchInputClass.Reserved, true),
                [GlitchInputs.OutfitChange] = (GlitchInputClass.Held, false),
                [GlitchInputs.Rebuild] = (GlitchInputClass.Held, false),
                [GlitchInputs.Thermal] = (GlitchInputClass.Held, false),
                [GlitchInputs.IdleFlicker] = (GlitchInputClass.Baseline, false),
            };

            Assert.AreEqual(expected.Count, _config.inputs.Count);
            foreach (var definition in _config.inputs)
            {
                Assert.AreEqual(expected[definition.id].Class, definition.inputClass, definition.id);
                Assert.AreEqual(expected[definition.id].Spatial, definition.spatial, definition.id);
            }
        }

        [Test]
        public void Touch_fires_alone_as_a_spatial_pulse()
        {
            _mixer.Impulse(GlitchInputs.TouchProximity, 1f, new Vector3(0f, 1.5f, 0f), 0.2f);
            _mixer.Tick(0.03f);

            AssertOnlyLevel(GlitchInputs.TouchProximity);
            Assert.AreEqual(0f, _mixer.Frame.Global);
            Assert.AreEqual(1, _mixer.Frame.PointCount);
            Assert.Greater(_mixer.Frame.Weights[0], 0f);
        }

        [Test]
        public void Particle_intersection_fires_alone_as_a_spatial_pulse()
        {
            _mixer.Impulse(GlitchInputs.ParticleIntersection, 0.6f, new Vector3(0.2f, 1f, 0f), 0.1f);
            _mixer.Tick(0.03f);

            AssertOnlyLevel(GlitchInputs.ParticleIntersection);
            Assert.AreEqual(0f, _mixer.Frame.Global);
            Assert.AreEqual(1, _mixer.Frame.PointCount);
        }

        [TestCase(GlitchInputs.OutfitChange)]
        [TestCase(GlitchInputs.Rebuild)]
        public void Held_event_fires_alone_on_the_whole_model(string input)
        {
            _mixer.SetHeld(input, true);
            _mixer.Tick(0.03f);

            AssertOnlyLevel(input);
            Assert.Greater(_mixer.Frame.Global, 0f);
            Assert.AreEqual(0, _mixer.Frame.PointCount);
        }

        [Test]
        public void Thermal_fires_alone_through_the_sustained_term_with_slow_follow()
        {
            _mixer.SetHeld(GlitchInputs.Thermal, true, 1f);
            _mixer.Tick(Dt);
            var early = _mixer.Frame.Sustained;
            Run(_config.sustainedFollow.riseSeconds * 3f);

            AssertOnlyLevel(GlitchInputs.Thermal);
            Assert.Less(early, 0.05f, "thermal must rise slowly, not jump");
            Assert.Greater(_mixer.Frame.Sustained, 0.9f);
            Assert.AreEqual(_config.sustainedWeight * _mixer.Frame.Sustained, _mixer.Frame.Global, 1e-4f);
        }

        [Test]
        public void Idle_flicker_is_continuous_and_near_threshold()
        {
            _config.idleFlickerLevel = 0.05f;
            var mixer = new GlitchMixer(_config);
            var min = float.PositiveInfinity;
            var max = 0f;
            for (var t = 0f; t < 5f; t += Dt)
            {
                mixer.Tick(Dt);
                min = Mathf.Min(min, mixer.Frame.Global);
                max = Mathf.Max(max, mixer.Frame.Global);
            }

            Assert.Greater(min, 0f, "idle flicker never drops to zero");
            Assert.LessOrEqual(max, _config.idleFlickerLevel + 1e-4f);
        }

        [Test]
        public void Reserved_scene_intersection_refuses_pulses()
        {
            Assert.Throws<System.ArgumentException>(() =>
                _mixer.Impulse(GlitchInputs.SceneIntersection, 1f, Vector3.zero, 0.1f));
        }

        [Test]
        public void Spatial_input_requires_a_point_and_non_spatial_refuses_one()
        {
            Assert.Throws<System.ArgumentException>(() => _mixer.Impulse(GlitchInputs.TouchProximity, 1f));
            Assert.Throws<System.ArgumentException>(() => _mixer.SetHeld(GlitchInputs.TouchProximity, true));
        }

        [Test]
        public void Instant_envelope_lasts_between_two_and_eight_tenths_of_a_second()
        {
            _mixer.Impulse(GlitchInputs.TouchProximity, 1f, Vector3.zero, 0.2f);
            var active = 0f;
            for (var t = 0f; t < 2f; t += Dt)
            {
                _mixer.Tick(Dt);
                if (_mixer.Level(GlitchInputs.TouchProximity) > 0f) active += Dt;
            }

            Assert.That(active, Is.InRange(0.2f - Dt, 0.8f + Dt));
        }

        [Test]
        public void Instant_envelope_clamp_keeps_duration_in_range()
        {
            var envelope = new InstantEnvelope { attack = 0.5f, release = 2f };
            envelope.Clamp();
            Assert.That(envelope.Total, Is.InRange(InstantEnvelope.MinTotal, InstantEnvelope.MaxTotal));

            envelope = new InstantEnvelope { attack = 0.01f, release = 0.01f };
            envelope.Clamp();
            Assert.That(envelope.Total, Is.InRange(InstantEnvelope.MinTotal, InstantEnvelope.MaxTotal));
        }

        [Test]
        public void Held_event_has_start_peak_low_plateau_and_end_peak()
        {
            _mixer.SetHeld(GlitchInputs.OutfitChange, true);
            var startPeak = PeakOver(0.3f, f => f.Global);
            Run(1f);
            var plateau = _mixer.Frame.Global;
            _mixer.SetHeld(GlitchInputs.OutfitChange, false);
            var endPeak = PeakOver(0.3f, f => f.Global);
            Run(1f);

            Assert.Greater(startPeak, 0.8f);
            Assert.AreEqual(_config.heldEnvelope.plateau * _config.eventWeight, plateau, 1e-3f);
            Assert.Greater(endPeak, plateau * 2f);
            Assert.AreEqual(0f, _mixer.Frame.Global, "released held event fades to zero");
        }

        [Test]
        public void Simultaneous_held_events_do_not_compound()
        {
            _mixer.SetHeld(GlitchInputs.OutfitChange, true);
            var single = PeakOver(0.3f, f => f.Global);

            var both = new GlitchMixer(_config);
            both.SetHeld(GlitchInputs.OutfitChange, true);
            both.SetHeld(GlitchInputs.Rebuild, true);
            var combined = 0f;
            for (var t = 0f; t < 0.3f; t += Dt)
            {
                both.Tick(Dt);
                combined = Mathf.Max(combined, both.Frame.Global);
            }

            Assert.AreEqual(single, combined, 1e-4f);
        }

        [Test]
        public void Simultaneous_spatial_hits_at_one_spot_do_not_compound()
        {
            var point = new Vector3(0f, 1.6f, 0f);
            _mixer.Impulse(GlitchInputs.TouchProximity, 1f, point, 0.2f);
            _mixer.Impulse(GlitchInputs.ParticleIntersection, 1f, point, 0.2f);
            _mixer.Impulse(GlitchInputs.ParticleIntersection, 1f, point, 0.2f);
            _mixer.Tick(_config.instantEnvelope.attack);

            var frame = _mixer.Frame;
            var atPoint = SpatialMask.Evaluate(point, frame.Points, frame.Weights, frame.PointCount);
            Assert.LessOrEqual(atPoint, _config.eventWeight + 1e-4f);
            Assert.LessOrEqual(frame.Peak, 1f);
        }

        [Test]
        public void Held_event_and_spatial_hit_add_but_saturate()
        {
            _config.eventWeight = 1f;
            _mixer.SetHeld(GlitchInputs.Rebuild, true);
            _mixer.Impulse(GlitchInputs.TouchProximity, 1f, Vector3.zero, 0.2f);
            for (var i = 0; i < 5; i++) _mixer.Tick(0.01f);

            Assert.LessOrEqual(_mixer.Frame.Peak, 1f);
        }

        [Test]
        public void Spatial_points_are_limited_to_four_strongest()
        {
            for (var i = 0; i < 7; i++)
                _mixer.Impulse(GlitchInputs.ParticleIntersection, 0.1f + 0.1f * i, new Vector3(i, 0f, 0f), 0.1f);
            _mixer.Tick(0.02f);

            var frame = _mixer.Frame;
            Assert.AreEqual(SpatialMask.MaxPoints, frame.PointCount);

            // Strengths were 0.1..0.7 at x = 0..6; the four strongest are x = 6, 5, 4, 3, in descending order.
            CollectionAssert.AreEqual(new[] { 6f, 5f, 4f, 3f }, new[] { frame.Points[0].x, frame.Points[1].x, frame.Points[2].x, frame.Points[3].x });
            for (var i = 1; i < frame.PointCount; i++)
                Assert.GreaterOrEqual(frame.Weights[i - 1], frame.Weights[i], "weights sorted descending");
            Assert.Greater(frame.Weights[3], 0f);
        }

        [Test]
        public void Solid_mode_ignores_every_input()
        {
            _mixer.Mode = PresentationMode.Solid;
            _config.idleFlickerLevel = 0.05f;

            _mixer.Impulse(GlitchInputs.TouchProximity, 1f, Vector3.zero, 0.2f);
            _mixer.Impulse(GlitchInputs.ParticleIntersection, 1f, Vector3.zero, 0.2f);
            _mixer.SetHeld(GlitchInputs.OutfitChange, true);
            _mixer.SetHeld(GlitchInputs.Rebuild, true);
            _mixer.SetHeld(GlitchInputs.Thermal, true, 1f);

            for (var t = 0f; t < 5f; t += Dt)
            {
                _mixer.Tick(Dt);
                Assert.AreEqual(0f, _mixer.Frame.Global);
                Assert.AreEqual(0, _mixer.Frame.PointCount);
                Assert.AreEqual(0f, _mixer.Frame.Sustained);
                Assert.AreEqual(0f, _mixer.Frame.Dropout);
            }

            foreach (var input in AllInputs) Assert.AreEqual(0f, _mixer.Level(input), input);
            CollectionAssert.IsEmpty(_bursts, "solid mode emits no glitch bursts");
        }

        [Test]
        public void Switching_to_solid_clears_state_already_in_progress()
        {
            _mixer.SetHeld(GlitchInputs.Rebuild, true);
            _mixer.Impulse(GlitchInputs.TouchProximity, 1f, Vector3.zero, 0.2f);
            _mixer.Tick(0.02f);

            _mixer.Mode = PresentationMode.Solid;
            _mixer.Tick(0.02f);

            Assert.AreEqual(0f, _mixer.Frame.Peak);
        }

        [Test]
        public void Bursts_are_emitted_per_input_and_rate_limited()
        {
            for (var i = 0; i < 10; i++)
            {
                _mixer.Impulse(GlitchInputs.ParticleIntersection, 1f, Vector3.zero, 0.1f);
                _mixer.Tick(0.01f);
            }

            _mixer.SetHeld(GlitchInputs.OutfitChange, true);

            Assert.LessOrEqual(_bursts.FindAll(b => b.Input == GlitchInputs.ParticleIntersection).Count, 1);
            Assert.AreEqual(1, _bursts.FindAll(b => b.Input == GlitchInputs.OutfitChange).Count);
        }

        [Test]
        public void Dropout_is_threshold_gated_and_rare()
        {
            _config.dropout.ratePerSecond = 50f; // force the probability; the gate and cooldown remain
            var mixer = new GlitchMixer(_config, seed: 3);
            var durations = new List<float>();
            mixer.Dropout += d => durations.Add(d);

            mixer.SetHeld(GlitchInputs.Thermal, true, 0.2f); // below threshold
            for (var t = 0f; t < 3f; t += Dt) mixer.Tick(Dt);
            Assert.IsEmpty(durations, "no dropout below threshold");

            for (var t = 0f; t < 3f; t += Dt)
            {
                // A pulse every frame keeps the spatial peak at full strength once the first pulses pass their attack.
                mixer.Impulse(GlitchInputs.TouchProximity, 1f, Vector3.zero, 0.2f);
                mixer.Tick(Dt);
            }

            Assert.IsNotEmpty(durations);
            Assert.LessOrEqual(durations.Count, Mathf.CeilToInt(3f / _config.dropout.cooldown) + 1);
            foreach (var duration in durations)
                Assert.That(duration, Is.InRange(_config.dropout.minDuration, _config.dropout.maxDuration));
        }

        [Test]
        public void Disabled_dropout_component_never_drops_out()
        {
            _config.dropout.ratePerSecond = 50f;
            _config.components.dropout = false;
            var mixer = new GlitchMixer(_config, seed: 3);
            var fired = false;
            mixer.Dropout += _ => fired = true;

            mixer.SetHeld(GlitchInputs.Rebuild, true);
            for (var t = 0f; t < 0.2f; t += Dt) mixer.Tick(Dt);

            Assert.IsFalse(fired);
        }

        [Test]
        public void Config_with_duplicate_input_is_rejected()
        {
            _config.inputs.Add(new GlitchInputDefinition(GlitchInputs.Rebuild, GlitchInputClass.Held, false, false));
            Assert.Throws<System.ArgumentException>(() => new GlitchMixer(_config));
        }
    }
}
