using System.Collections.Generic;
using Holostudio.Avatar.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Holostudio.Avatar.Presentation.Tests
{
    // 04 §4.2 modes, §4.3 held inputs from avatar activity, §4.5 sound hooks, §4.6 weather budget, shader validity.
    public sealed class HologramPresenterTests
    {
        private TestAvatar _avatar;
        private PresentationConfig _config;
        private GameObject _presenterObject;
        private HologramPresenter _presenter;

        [SetUp]
        public void SetUp()
        {
            _avatar = new TestAvatar();
            _config = ScriptableObject.CreateInstance<PresentationConfig>();
            _config.idleFlickerLevel = 0f;
            _config.dropout.ratePerSecond = 0f;
            _presenterObject = new GameObject("Presenter");
            _presenter = _presenterObject.AddComponent<HologramPresenter>();
            _presenter.Initialise(_config);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_presenterObject);
            _avatar.Dispose();
            Object.DestroyImmediate(_config);
        }

        [Test]
        public void Hologram_shader_compiles_without_errors()
        {
            var shader = Shader.Find(HologramPresenter.ShaderName);
            Assert.IsNotNull(shader, "shader not found");
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), string.Join("\n", ErrorMessages(shader)));
        }

        [Test]
        public void Hologram_is_the_default_mode()
        {
            Assert.AreEqual(PresentationMode.Hologram, _config.defaultMode);
            Assert.AreEqual(PresentationMode.Hologram, _presenter.Mode);
        }

        [Test]
        public void Binding_in_hologram_mode_replaces_surface_materials_and_solid_restores_them()
        {
            var renderer = _avatar.Humanoid.Renderer;
            var source = _avatar.Humanoid.Material;

            _presenter.Bind(_avatar);
            Assert.AreSame(_presenter.HologramMaterial, renderer.sharedMaterial);
            Assert.AreEqual(HologramPresenter.ShaderName, renderer.sharedMaterial.shader.name);

            _presenter.Mode = PresentationMode.Solid;
            Assert.AreSame(source, renderer.sharedMaterial);

            _presenter.Mode = PresentationMode.Hologram;
            Assert.AreSame(_presenter.HologramMaterial, renderer.sharedMaterial);

            _presenter.Unbind();
            Assert.AreSame(source, renderer.sharedMaterial);
        }

        [Test]
        public void Presentation_adds_no_material_slots()
        {
            var renderer = _avatar.Humanoid.Renderer;
            var slots = renderer.sharedMaterials.Length;

            _presenter.Bind(_avatar);

            Assert.AreEqual(slots, renderer.sharedMaterials.Length, "hologram replaces the pass, it does not add draw calls");
        }

        [Test]
        public void Avatar_rebuild_and_outfit_change_drive_the_held_inputs()
        {
            _presenter.Bind(_avatar);

            _avatar.Activity = AvatarActivity.Rebuilding;
            _presenter.Step(0.02f);
            Assert.Greater(_presenter.Mixer.Level(GlitchInputs.Rebuild), 0f);
            Assert.AreEqual(0f, _presenter.Mixer.Level(GlitchInputs.OutfitChange));

            _avatar.Activity = AvatarActivity.ChangingOutfit;
            _presenter.Step(0.02f);
            Assert.Greater(_presenter.Mixer.Level(GlitchInputs.OutfitChange), 0f);
        }

        [Test]
        public void Returning_to_hologram_resumes_a_rebuild_still_in_progress()
        {
            _presenter.Bind(_avatar);
            _presenter.Mode = PresentationMode.Solid;
            _avatar.Activity = AvatarActivity.Rebuilding;
            _presenter.Step(0.02f);
            Assert.AreEqual(0f, _presenter.Mixer.Level(GlitchInputs.Rebuild), "solid ignores the rebuild");

            _presenter.Mode = PresentationMode.Hologram;
            _presenter.Step(0.02f);
            Assert.Greater(_presenter.Mixer.Level(GlitchInputs.Rebuild), 0f);
        }

        [Test]
        public void Sound_hooks_are_emitted_and_nothing_is_played()
        {
            var bursts = new List<string>();
            var modes = new List<PresentationMode>();
            _presenter.GlitchBurst += (_, input) => bursts.Add(input);
            _presenter.ModeChanged += mode => modes.Add(mode);
            _presenter.Bind(_avatar);

            _avatar.Activity = AvatarActivity.ChangingOutfit;
            _presenter.Mode = PresentationMode.Solid;

            CollectionAssert.AreEqual(new[] { GlitchInputs.OutfitChange }, bursts);
            CollectionAssert.AreEqual(new[] { PresentationMode.Solid }, modes);
            Assert.IsNull(_presenterObject.GetComponent<AudioSource>());
        }

        [Test]
        public void Weather_budget_is_bounded_by_the_tier_budget()
        {
            _presenter.Bind(_avatar);
            var weather = _presenterObject.AddComponent<WeatherSystem>();
            weather.Configure(_presenter);
            var rain = WeatherPreset.CreateRain();
            try
            {
                rain.maxParticles = 400;
                _config.particleBudget = 200;
                weather.Play(rain);

                Assert.AreEqual(200, weather.EffectiveBudget);
                Assert.AreEqual(200, weather.Particles.main.maxParticles);
            }
            finally
            {
                weather.Stop();
                Object.DestroyImmediate(rain);
            }
        }

        [Test]
        public void Default_presets_exist_for_every_catalog_weather()
        {
            foreach (var preset in new[] { WeatherPreset.CreateRain(), WeatherPreset.CreateSnow(), WeatherPreset.CreateSteam(), WeatherPreset.CreateDust() })
            {
                Assert.LessOrEqual(preset.maxParticles, 400, preset.presetId);
                Assert.Greater(preset.emissionRate, 0f, preset.presetId);
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void Simulated_rain_over_the_avatar_produces_intersections_with_regions()
        {
            _presenter.Bind(_avatar);
            var weather = _presenterObject.AddComponent<WeatherSystem>();
            weather.Configure(_presenter);
            var rain = WeatherPreset.CreateRain();
            var regions = new HashSet<BodyRegion>();
            weather.Intersected += hit => regions.Add(hit.Region);
            try
            {
                weather.Play(rain);
                var peakLevel = 0f;
                for (var i = 0; i < 90; i++)
                {
                    weather.Particles.Simulate(1f / 30f, true, false, true);
                    weather.DetectIntersections();
                    _presenter.Step(1f / 30f);
                    peakLevel = Mathf.Max(peakLevel, _presenter.Mixer.Level(GlitchInputs.ParticleIntersection));
                }

                Assert.IsNotEmpty(regions, "rain falling over the avatar never entered a capsule");
                Assert.Greater(peakLevel, 0f, "intersections never reached the glitch mixer");
            }
            finally
            {
                weather.Stop();
                Object.DestroyImmediate(rain);
            }
        }

        private static IEnumerable<string> ErrorMessages(Shader shader)
        {
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                if (message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    yield return $"{message.file}:{message.line} {message.message}";
        }
    }
}
