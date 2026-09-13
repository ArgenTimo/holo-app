using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>
    /// Spawns a weather preset around the presenter's avatar and feeds <c>particle_intersection</c>. Intersections are
    /// exact because both sides are ours: particles are tested against body capsules (04 §4.6).
    /// </summary>
    public sealed class WeatherSystem : MonoBehaviour
    {
        private const string ParticleShader = "Universal Render Pipeline/Particles/Unlit";

        [SerializeField] private HologramPresenter presenter;
        [SerializeField] private WeatherPreset preset;
        [SerializeField] private Material particleMaterial;

        private readonly ParticleIntersectionDetector _detector = new ParticleIntersectionDetector();
        private readonly List<ParticleHit> _hits = new List<ParticleHit>();
        private ParticleSystem _system;
        private ParticleSystem.Particle[] _particles = Array.Empty<ParticleSystem.Particle>();
        private Vector3[] _positions = Array.Empty<Vector3>();
        private uint[] _ids = Array.Empty<uint>();
        private Material _ownedMaterial;

        /// <summary>Raised for every particle entering the avatar, with its body region (analytics, tests).</summary>
        public event Action<ParticleHit> Intersected;

        public WeatherPreset Preset => preset;

        public ParticleSystem Particles => _system;

        /// <summary>Alive-particle cap actually applied: the preset's, bounded by the configured tier budget.</summary>
        public int EffectiveBudget => preset == null || presenter == null ? 0 : Mathf.Min(preset.maxParticles, presenter.Config.particleBudget);

        public void Configure(HologramPresenter targetPresenter) => presenter = targetPresenter;

        public void Play(WeatherPreset weather)
        {
            preset = weather != null ? weather : throw new ArgumentNullException(nameof(weather));
            Stop();
            BuildSystem();
            _system.Play();
        }

        public void Stop()
        {
            _detector.Reset();
            if (_system == null) return;
            var go = _system.gameObject;
            _system = null;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        /// <summary>Tests the current particles against the avatar. Called from LateUpdate; tests call it directly.</summary>
        public int DetectIntersections()
        {
            var avatar = presenter != null ? presenter.Avatar : null;
            if (_system == null || avatar == null || (avatar.Activity & AvatarActivity.Rebuilding) != 0) return 0;

            var count = _system.GetParticles(_particles);
            for (var i = 0; i < count; i++)
            {
                _positions[i] = _particles[i].position;
                _ids[i] = _particles[i].randomSeed;
            }

            _detector.Detect(avatar.Outputs.Colliders, _positions, _ids, count, _hits);
            foreach (var hit in _hits)
            {
                presenter.ReportParticleHit(hit, preset.intersectionStrength);
                Intersected?.Invoke(hit);
            }

            return _hits.Count;
        }

        private void LateUpdate()
        {
            FollowAvatar();
            DetectIntersections();
        }

        private void OnDestroy()
        {
            Stop();
            if (_ownedMaterial == null) return;
            if (Application.isPlaying) Destroy(_ownedMaterial);
            else DestroyImmediate(_ownedMaterial);
        }

        private void FollowAvatar()
        {
            var avatar = presenter != null ? presenter.Avatar : null;
            if (_system == null || avatar == null) return;
            var root = avatar.Root;
            _system.transform.SetPositionAndRotation(root.position, root.rotation);
            _system.transform.localScale = root.lossyScale;
        }

        private void BuildSystem()
        {
            var go = new GameObject("Weather_" + preset.presetId);
            go.transform.SetParent(transform, false);
            _system = go.AddComponent<ParticleSystem>();
            _system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var budget = EffectiveBudget;
            var main = _system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = budget;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(preset.lifetime.x, preset.lifetime.y);
            main.startSize = new ParticleSystem.MinMaxCurve(preset.size.x, preset.size.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(preset.speed.x, preset.speed.y);
            main.startColor = preset.colour;
            main.gravityModifier = 0f;

            var emission = _system.emission;
            emission.rateOverTime = preset.emissionRate;

            var shape = _system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = preset.volumeSize;
            shape.position = preset.volumeOffset;
            shape.rotation = Quaternion.LookRotation(preset.direction.sqrMagnitude > 0f ? preset.direction.normalized : Vector3.down).eulerAngles;
            shape.randomDirectionAmount = 0f;

            if (preset.turbulence > 0f)
            {
                var noise = _system.noise;
                noise.enabled = true;
                noise.strength = preset.turbulence;
                noise.frequency = 0.5f;
            }

            var particleRenderer = go.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = preset.velocityStretch > 0f ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            particleRenderer.velocityScale = preset.velocityStretch;
            particleRenderer.lengthScale = preset.velocityStretch > 0f ? 1f : 0f;
            particleRenderer.sharedMaterial = ResolveMaterial();

            _particles = new ParticleSystem.Particle[Mathf.Max(1, budget)];
            _positions = new Vector3[_particles.Length];
            _ids = new uint[_particles.Length];
            FollowAvatar();
        }

        private Material ResolveMaterial()
        {
            if (particleMaterial != null) return particleMaterial;
            if (_ownedMaterial != null) return _ownedMaterial;
            var shader = Shader.Find(ParticleShader) ?? Shader.Find("Sprites/Default");
            _ownedMaterial = new Material(shader) { name = "Weather (runtime)", hideFlags = HideFlags.DontSave };
            return _ownedMaterial;
        }
    }
}
