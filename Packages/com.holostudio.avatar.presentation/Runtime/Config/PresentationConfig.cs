using System;
using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>Presentation mode (04 §4.2). The hologram is product identity; solid is a choice, not "effects off".</summary>
    public enum PresentationMode
    {
        Hologram = 0,
        Solid = 1,
    }

    /// <summary>Sharp attack, soft release. Total duration is kept within 0.2–0.8 s (04 §4.3).</summary>
    [Serializable]
    public sealed class InstantEnvelope
    {
        public const float MinTotal = 0.2f;
        public const float MaxTotal = 0.8f;

        [Min(0.001f)] public float attack = 0.04f;
        [Min(0.001f)] public float release = 0.4f;

        public float Total => attack + release;

        /// <summary>Envelope value in [0, 1] at <paramref name="age"/> seconds after the impulse.</summary>
        public float Evaluate(float age)
        {
            if (age < 0f || age >= Total) return 0f;
            if (age < attack) return age / attack;
            var t = (age - attack) / release;
            return (1f - t) * (1f - t); // soft release
        }

        public void Clamp()
        {
            attack = Mathf.Max(0.001f, attack);
            release = Mathf.Max(0.001f, release);
            var total = Total;
            if (total < MinTotal) release += MinTotal - total;
            if (total > MaxTotal) release = Mathf.Max(0.001f, MaxTotal - attack);
            if (Total > MaxTotal) attack = MaxTotal - release;
        }
    }

    /// <summary>Held event: start peak, low plateau for the whole duration, end peak (04 §4.3).</summary>
    [Serializable]
    public sealed class HeldEnvelope
    {
        [Range(0f, 1f)] public float startPeak = 1f;
        [Range(0f, 1f)] public float plateau = 0.2f;
        [Range(0f, 1f)] public float endPeak = 0.9f;
    }

    /// <summary>Slow first-order follow for sustained inputs (thermal).</summary>
    [Serializable]
    public sealed class SustainedFollow
    {
        [Min(0.01f)] public float riseSeconds = 4f;
        [Min(0.01f)] public float fallSeconds = 8f;
    }

    [Serializable]
    public sealed class DropoutSettings
    {
        /// <summary>Intensity at or above which a dropout may occur.</summary>
        [Range(0f, 1f)] public float threshold = 0.85f;

        /// <summary>Expected dropouts per second while above threshold.</summary>
        [Min(0f)] public float ratePerSecond = 0.6f;

        [Min(0.01f)] public float minDuration = 0.05f;
        [Min(0.01f)] public float maxDuration = 0.12f;

        /// <summary>Minimum time between dropouts — dropout is rare by rule.</summary>
        [Min(0f)] public float cooldown = 1.5f;
    }

    [Serializable]
    public sealed class HologramLook
    {
        [ColorUsage(false, true)] public Color accent = new Color(0.35f, 0.85f, 1.2f, 1f);

        /// <summary>Albedo desaturation toward the accent (04 §4.2.1). Default within 0.5–0.65.</summary>
        [Range(0f, 1f)] public float albedoTint = 0.6f;

        [Range(0f, 1f)] public float alphaCentre = 0.35f;
        [Range(0f, 1f)] public float alphaEdge = 0.9f;
        [Range(0.5f, 8f)] public float fresnelPower = 2.5f;
        [Min(0f)] public float rimIntensity = 1.6f;

        [Min(1f)] public float scanlineDensity = 140f;
        public float scanlineSpeed = 0.6f;
        [Range(0f, 1f)] public float scanlineStrength = 0.35f;

        [Min(0f)] public float chromaticAmplitude = 0.012f;
        [Min(0f)] public float vertexDisplacement = 0.025f;
        [Min(0f)] public float displacementBandSpeed = 1.2f;
        [Range(0f, 1f)] public float tearThreshold = 0.55f;
        [Min(0f)] public float tearStrength = 0.06f;
        [Range(0f, 1f)] public float flickerDepth = 0.35f;
        [Range(0f, 1f)] public float thermalHueShift = 0.5f;
    }

    /// <summary>
    /// Components that may be removed under budget pressure, in the fixed order dropout, tear bands, vertex
    /// displacement, chromatic separation (04 §4.8). Transparency, scanlines and rim cannot be disabled.
    /// </summary>
    [Serializable]
    public sealed class DegradableComponents
    {
        public bool dropout = true;
        public bool tearBands = true;
        public bool vertexDisplacement = true;
        public bool chromaticSeparation = true;
    }

    /// <summary>All presentation parameters, tunable without recompiling (04 §4.4).</summary>
    [CreateAssetMenu(menuName = "Holostudio/Presentation Config", fileName = "PresentationConfig")]
    public sealed class PresentationConfig : ScriptableObject
    {
        public PresentationMode defaultMode = PresentationMode.Hologram;

        public List<GlitchInputDefinition> inputs = DefaultInputs();

        [Min(0f)] public float eventWeight = 1f;
        [Min(0f)] public float sustainedWeight = 0.35f;

        [Range(0f, 0.2f)] public float idleFlickerLevel = 0.05f;
        [Min(0f)] public float idleFlickerFrequency = 1.7f;

        public InstantEnvelope instantEnvelope = new InstantEnvelope();
        public HeldEnvelope heldEnvelope = new HeldEnvelope();
        public SustainedFollow sustainedFollow = new SustainedFollow();
        public DropoutSettings dropout = new DropoutSettings();

        /// <summary>Minimum seconds between two sound/analytics bursts of the same input.</summary>
        [Min(0f)] public float burstCooldown = 0.15f;

        /// <summary>Radius of a touch glitch point, metres at avatar scale 1.</summary>
        [Min(0.01f)] public float touchRadius = 0.18f;

        /// <summary>How far outside a capsule a touch still counts, metres at avatar scale 1.</summary>
        [Min(0f)] public float touchMargin = 0.12f;

        /// <summary>Radius of a particle intersection glitch point, metres at avatar scale 1.</summary>
        [Min(0.01f)] public float particleHitRadius = 0.12f;

        /// <summary>Maximum alive particles for the current tier (10 §10.1: 200 mid, 400 high).</summary>
        [Range(0, 400)] public int particleBudget = 200;

        public HologramLook look = new HologramLook();
        public DegradableComponents components = new DegradableComponents();

        public static List<GlitchInputDefinition> DefaultInputs() => new List<GlitchInputDefinition>
        {
            new GlitchInputDefinition(GlitchInputs.TouchProximity, GlitchInputClass.Instant, spatial: true, sustained: false),
            new GlitchInputDefinition(GlitchInputs.ParticleIntersection, GlitchInputClass.Instant, spatial: true, sustained: false),
            new GlitchInputDefinition(GlitchInputs.SceneIntersection, GlitchInputClass.Reserved, spatial: true, sustained: false),
            new GlitchInputDefinition(GlitchInputs.OutfitChange, GlitchInputClass.Held, spatial: false, sustained: false),
            new GlitchInputDefinition(GlitchInputs.Rebuild, GlitchInputClass.Held, spatial: false, sustained: false),
            new GlitchInputDefinition(GlitchInputs.Thermal, GlitchInputClass.Held, spatial: false, sustained: true),
            new GlitchInputDefinition(GlitchInputs.IdleFlicker, GlitchInputClass.Baseline, spatial: false, sustained: false),
        };

        private void OnValidate()
        {
            instantEnvelope.Clamp();
            if (dropout.maxDuration < dropout.minDuration) dropout.maxDuration = dropout.minDuration;
        }
    }
}
