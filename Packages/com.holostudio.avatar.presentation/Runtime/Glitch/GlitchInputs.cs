using System;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>How a glitch input produces intensity (04 §4.3, "Input classes").</summary>
    public enum GlitchInputClass
    {
        /// <summary>Defined but not produced yet (scene_intersection). Pulses are refused.</summary>
        Reserved = 0,

        /// <summary>A configured continuous level; nothing produces it.</summary>
        Baseline = 1,

        /// <summary>Producer reports impulses; the mixer shapes them with the instant envelope.</summary>
        Instant = 2,

        /// <summary>Producer holds a level while a condition is true; the mixer shapes start, plateau and end.</summary>
        Held = 3,
    }

    /// <summary>Named glitch inputs. Identifiers are data keys in <see cref="PresentationConfig"/>.</summary>
    public static class GlitchInputs
    {
        public const string TouchProximity = "touch_proximity";
        public const string OutfitChange = "outfit_change";
        public const string Rebuild = "rebuild";
        public const string Thermal = "thermal";
        public const string ParticleIntersection = "particle_intersection";
        public const string IdleFlicker = "idle_flicker";
        public const string SceneIntersection = "scene_intersection";
    }

    /// <summary>
    /// Declares an input's class and whether it is spatial. The mixer reads these; it does not know inputs by name
    /// beyond the reserved identifiers above.
    /// </summary>
    [Serializable]
    public sealed class GlitchInputDefinition
    {
        public string id;
        public GlitchInputClass inputClass;

        /// <summary>Spatial inputs carry object-space points and are multiplied by the mask (04 §4.3).</summary>
        public bool spatial;

        /// <summary>Held inputs that feed the sustained term with a slow follow and no peaks (thermal).</summary>
        public bool sustained;

        public GlitchInputDefinition()
        {
        }

        public GlitchInputDefinition(string id, GlitchInputClass inputClass, bool spatial, bool sustained)
        {
            this.id = id;
            this.inputClass = inputClass;
            this.spatial = spatial;
            this.sustained = sustained;
        }
    }
}
