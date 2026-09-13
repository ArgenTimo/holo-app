using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>
    /// A weather preset (04 §4.6): own particles spawned around the avatar, never driven by scene depth. Presets are
    /// data; the defaults below seed the four catalog presets and are meant to be saved as assets and tuned.
    /// </summary>
    [CreateAssetMenu(menuName = "Holostudio/Weather Preset", fileName = "WeatherPreset")]
    public sealed class WeatherPreset : ScriptableObject
    {
        public string presetId = "rain";

        [Range(0, 400)] public int maxParticles = 200;
        [Min(0f)] public float emissionRate = 120f;
        public Vector2 lifetime = new Vector2(0.6f, 0.9f);
        public Vector2 size = new Vector2(0.008f, 0.012f);
        public Vector2 speed = new Vector2(5f, 7f);

        /// <summary>Direction particles travel, avatar space.</summary>
        public Vector3 direction = Vector3.down;

        /// <summary>Emission volume, metres at avatar scale 1, centred at <see cref="volumeOffset"/>.</summary>
        public Vector3 volumeSize = new Vector3(1.4f, 0.1f, 1.4f);

        public Vector3 volumeOffset = new Vector3(0f, 2.3f, 0f);

        /// <summary>0 renders billboards; above 0 stretches along velocity (rain streaks).</summary>
        [Min(0f)] public float velocityStretch = 0.04f;

        [Min(0f)] public float turbulence;
        public Color colour = new Color(0.75f, 0.9f, 1f, 0.55f);

        /// <summary>Glitch strength of one particle entering the avatar.</summary>
        [Range(0f, 1f)] public float intersectionStrength = 0.6f;

        public static WeatherPreset CreateRain() => Create("rain", p => { });

        public static WeatherPreset CreateSnow() => Create("snow", p =>
        {
            p.maxParticles = 160;
            p.emissionRate = 40f;
            p.lifetime = new Vector2(3.5f, 4.5f);
            p.size = new Vector2(0.015f, 0.03f);
            p.speed = new Vector2(0.45f, 0.7f);
            p.velocityStretch = 0f;
            p.turbulence = 0.25f;
            p.colour = new Color(1f, 1f, 1f, 0.85f);
            p.intersectionStrength = 0.4f;
        });

        public static WeatherPreset CreateSteam() => Create("steam", p =>
        {
            p.maxParticles = 80;
            p.emissionRate = 18f;
            p.lifetime = new Vector2(2.5f, 3.5f);
            p.size = new Vector2(0.25f, 0.45f);
            p.speed = new Vector2(0.25f, 0.45f);
            p.direction = Vector3.up;
            p.volumeSize = new Vector3(0.8f, 0.05f, 0.8f);
            p.volumeOffset = new Vector3(0f, 0.05f, 0f);
            p.velocityStretch = 0f;
            p.turbulence = 0.15f;
            p.colour = new Color(0.9f, 0.95f, 1f, 0.18f);
            p.intersectionStrength = 0.25f;
        });

        public static WeatherPreset CreateDust() => Create("dust", p =>
        {
            p.maxParticles = 120;
            p.emissionRate = 12f;
            p.lifetime = new Vector2(8f, 12f);
            p.size = new Vector2(0.004f, 0.009f);
            p.speed = new Vector2(0.01f, 0.04f);
            p.direction = new Vector3(0.3f, 0.1f, 0.2f);
            p.volumeSize = new Vector3(1.6f, 2f, 1.6f);
            p.volumeOffset = new Vector3(0f, 1f, 0f);
            p.velocityStretch = 0f;
            p.turbulence = 0.03f;
            p.colour = new Color(1f, 0.95f, 0.8f, 0.6f);
            p.intersectionStrength = 0.15f;
        });

        private static WeatherPreset Create(string id, System.Action<WeatherPreset> configure)
        {
            var preset = CreateInstance<WeatherPreset>();
            preset.name = id;
            preset.presetId = id;
            configure(preset);
            return preset;
        }
    }
}
