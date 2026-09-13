using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>
    /// Presents any <see cref="IAvatarInstance"/> as a hologram or solid (04). Contains no character-specific code and no
    /// knowledge of the avatar's source. Emits sound hooks; never plays audio (04 §4.5).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HologramPresenter : MonoBehaviour
    {
        public const string ShaderName = "Holostudio/Hologram";
        public const string KeywordDisplace = "_HOLO_DISPLACE";
        public const string KeywordTear = "_HOLO_TEAR";
        public const string KeywordChroma = "_HOLO_CHROMA";

        private static class Ids
        {
            public static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
            public static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");
            public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
            public static readonly int GlitchGlobal = Shader.PropertyToID("_GlitchGlobal");
            public static readonly int GlitchSustained = Shader.PropertyToID("_GlitchSustained");
            public static readonly int GlitchDropout = Shader.PropertyToID("_GlitchDropout");
            public static readonly int GlitchPoints = Shader.PropertyToID("_GlitchPoints");
            public static readonly int GlitchWeights = Shader.PropertyToID("_GlitchWeights");
            public static readonly int Accent = Shader.PropertyToID("_AccentColor");
            public static readonly int AlbedoTint = Shader.PropertyToID("_AlbedoTint");
            public static readonly int AlphaCentre = Shader.PropertyToID("_AlphaCentre");
            public static readonly int AlphaEdge = Shader.PropertyToID("_AlphaEdge");
            public static readonly int FresnelPower = Shader.PropertyToID("_FresnelPower");
            public static readonly int RimIntensity = Shader.PropertyToID("_RimIntensity");
            public static readonly int ScanlineDensity = Shader.PropertyToID("_ScanlineDensity");
            public static readonly int ScanlineSpeed = Shader.PropertyToID("_ScanlineSpeed");
            public static readonly int ScanlineStrength = Shader.PropertyToID("_ScanlineStrength");
            public static readonly int ChromaticAmplitude = Shader.PropertyToID("_ChromaticAmplitude");
            public static readonly int VertexDisplacement = Shader.PropertyToID("_VertexDisplacement");
            public static readonly int DisplacementBandSpeed = Shader.PropertyToID("_DisplacementBandSpeed");
            public static readonly int TearThreshold = Shader.PropertyToID("_TearThreshold");
            public static readonly int TearStrength = Shader.PropertyToID("_TearStrength");
            public static readonly int FlickerDepth = Shader.PropertyToID("_FlickerDepth");
            public static readonly int ThermalHueShift = Shader.PropertyToID("_ThermalHueShift");
        }

        private sealed class RendererBinding
        {
            public Renderer Renderer;
            public Material[] Original;
            public readonly List<IAvatarSurface> Surfaces = new List<IAvatarSurface>();
        }

        [SerializeField] private PresentationConfig config;
        [SerializeField] private Shader hologramShader;

        private readonly List<RendererBinding> _bindings = new List<RendererBinding>();
        private readonly Vector4[] _worldPoints = new Vector4[SpatialMask.MaxPoints];
        private readonly float[] _weights = new float[SpatialMask.MaxPoints];
        private MaterialPropertyBlock _block;
        private GlitchMixer _mixer;
        private Material _material;
        private IAvatarInstance _avatar;

        /// <summary>(intensity, input id) when a glitch burst starts.</summary>
        public event Action<float, string> GlitchBurst;

        public event Action<PresentationMode> ModeChanged;

        /// <summary>Duration in seconds when a dropout starts.</summary>
        public event Action<float> DropoutStarted;

        public PresentationConfig Config => config;

        public IAvatarInstance Avatar => _avatar;

        /// <summary>The shared hologram material, or null before initialisation.</summary>
        public Material HologramMaterial => _material;

        public GlitchMixer Mixer
        {
            get
            {
                EnsureInitialised();
                return _mixer;
            }
        }

        public PresentationMode Mode
        {
            get => Mixer.Mode;
            set
            {
                if (Mixer.Mode == value) return;
                _mixer.Mode = value;
                if (value == PresentationMode.Hologram && _avatar != null) SyncHeldInputs(_avatar);
                ApplyMaterials();
                ModeChanged?.Invoke(value);
            }
        }

        /// <summary>Sets up from code. Components placed in a scene initialise from their serialised fields instead.</summary>
        public void Initialise(PresentationConfig presentationConfig, Shader shader = null, int seed = 0)
        {
            if (_mixer != null) throw new InvalidOperationException("presenter is already initialised");
            config = presentationConfig;
            if (shader != null) hologramShader = shader;
            CreateMixer(seed);
        }

        public void Bind(IAvatarInstance avatar)
        {
            if (avatar == null) throw new ArgumentNullException(nameof(avatar));
            EnsureInitialised();
            Unbind();

            _avatar = avatar;
            foreach (var surface in avatar.Surfaces)
            {
                if (surface.Renderer == null) continue;
                var binding = _bindings.Find(b => b.Renderer == surface.Renderer);
                if (binding == null)
                {
                    binding = new RendererBinding { Renderer = surface.Renderer, Original = surface.Renderer.sharedMaterials };
                    _bindings.Add(binding);
                }

                binding.Surfaces.Add(surface);
            }

            avatar.StateChanged += OnAvatarStateChanged;
            SyncHeldInputs(avatar);
            ApplyMaterials();
        }

        public void Unbind()
        {
            if (_avatar != null) _avatar.StateChanged -= OnAvatarStateChanged;
            foreach (var binding in _bindings)
            {
                if (binding.Renderer == null) continue;
                binding.Renderer.sharedMaterials = binding.Original;
                ClearBlocks(binding);
            }

            _bindings.Clear();
            _avatar = null;
            if (_mixer != null)
            {
                _mixer.SetHeld(GlitchInputs.Rebuild, false);
                _mixer.SetHeld(GlitchInputs.OutfitChange, false);
            }
        }

        /// <summary>Touch near the silhouette at a world point (input <c>touch_proximity</c>).</summary>
        public void ReportTouch(Vector3 worldPoint, float strength)
        {
            if (_avatar == null) return;
            ReportSpatial(GlitchInputs.TouchProximity, worldPoint, strength, config.touchRadius);
        }

        /// <summary>A weather particle entered the avatar volume (input <c>particle_intersection</c>).</summary>
        public void ReportParticleHit(ParticleHit hit, float strength)
        {
            if (_avatar == null) return;
            ReportSpatial(GlitchInputs.ParticleIntersection, hit.WorldPoint, strength, config.particleHitRadius);
        }

        /// <summary>Device thermal or frame-time degradation level in [0, 1] (input <c>thermal</c>).</summary>
        public void SetThermal(float level) => Mixer.SetHeld(GlitchInputs.Thermal, level > 0f, level);

        /// <summary>Advances the mixer and pushes the frame to the renderers. Called from LateUpdate; tests call it directly.</summary>
        public void Step(float deltaTime)
        {
            EnsureInitialised();
            _mixer.Tick(deltaTime);
            if (_avatar == null) return;
            PushFrame();
        }

        private void LateUpdate() => Step(Time.deltaTime);

        private void OnDestroy()
        {
            Unbind();
            if (_mixer != null)
            {
                _mixer.GlitchBurst -= ForwardBurst;
                _mixer.Dropout -= ForwardDropout;
            }

            if (_material != null)
            {
                if (Application.isPlaying) Destroy(_material);
                else DestroyImmediate(_material);
            }
        }

        private void EnsureInitialised()
        {
            if (_mixer == null) CreateMixer(0);
        }

        private void CreateMixer(int seed)
        {
            if (config == null) throw new InvalidOperationException("HologramPresenter needs a PresentationConfig");
            var shader = hologramShader != null ? hologramShader : Shader.Find(ShaderName);
            if (shader == null) throw new InvalidOperationException($"shader '{ShaderName}' not found");

            _block = new MaterialPropertyBlock();
            _material = new Material(shader) { name = "Hologram (runtime)", hideFlags = HideFlags.DontSave };
            _mixer = new GlitchMixer(config, seed);
            _mixer.GlitchBurst += ForwardBurst;
            _mixer.Dropout += ForwardDropout;
            ApplyLook();
        }

        private void ForwardBurst(float intensity, string input) => GlitchBurst?.Invoke(intensity, input);

        private void ForwardDropout(float duration) => DropoutStarted?.Invoke(duration);

        private void OnAvatarStateChanged(IAvatarInstance avatar) => SyncHeldInputs(avatar);

        private void SyncHeldInputs(IAvatarInstance avatar)
        {
            _mixer.SetHeld(GlitchInputs.Rebuild, (avatar.Activity & AvatarActivity.Rebuilding) != 0);
            _mixer.SetHeld(GlitchInputs.OutfitChange, (avatar.Activity & AvatarActivity.ChangingOutfit) != 0);
        }

        private void ReportSpatial(string input, Vector3 worldPoint, float strength, float radiusAtUnitScale)
        {
            var root = _avatar.Root;
            var local = root.InverseTransformPoint(worldPoint);
            Mixer.Impulse(input, strength, local, radiusAtUnitScale);
        }

        private void ApplyMaterials()
        {
            var hologram = _mixer.Mode == PresentationMode.Hologram;
            foreach (var binding in _bindings)
            {
                if (binding.Renderer == null) continue;
                var materials = (Material[])binding.Original.Clone();
                foreach (var surface in binding.Surfaces)
                {
                    if (surface.SubmeshIndex < 0 || surface.SubmeshIndex >= materials.Length) continue;
                    materials[surface.SubmeshIndex] = hologram ? _material : surface.SourceMaterial;
                }

                binding.Renderer.sharedMaterials = materials;
                if (!hologram) ClearBlocks(binding);
            }
        }

        private static void ClearBlocks(RendererBinding binding)
        {
            for (var i = 0; i < binding.Original.Length; i++) binding.Renderer.SetPropertyBlock(null, i);
        }

        private void PushFrame()
        {
            if (_mixer.Mode != PresentationMode.Hologram) return;
            ApplyLook();

            var frame = _mixer.Frame;
            var root = _avatar.Root;
            var rootScale = root.lossyScale;
            var scale = Mathf.Max(Mathf.Abs(rootScale.x), Mathf.Max(Mathf.Abs(rootScale.y), Mathf.Abs(rootScale.z)));
            for (var i = 0; i < SpatialMask.MaxPoints; i++)
            {
                if (i < frame.PointCount)
                {
                    var world = root.TransformPoint(frame.Points[i]);
                    _worldPoints[i] = new Vector4(world.x, world.y, world.z, frame.Points[i].w * scale);
                    _weights[i] = frame.Weights[i];
                }
                else
                {
                    _worldPoints[i] = Vector4.zero;
                    _weights[i] = 0f;
                }
            }

            foreach (var binding in _bindings)
            {
                if (binding.Renderer == null) continue;
                foreach (var surface in binding.Surfaces)
                {
                    _block.Clear();
                    _block.SetTexture(Ids.BaseMap, surface.Albedo != null ? surface.Albedo : Texture2D.whiteTexture);
                    _block.SetVector(Ids.BaseMapSt, surface.AlbedoScaleOffset);
                    _block.SetColor(Ids.BaseColor, surface.BaseColor);
                    _block.SetFloat(Ids.GlitchGlobal, frame.Global);
                    _block.SetFloat(Ids.GlitchSustained, frame.Sustained);
                    _block.SetFloat(Ids.GlitchDropout, frame.Dropout);
                    _block.SetVectorArray(Ids.GlitchPoints, _worldPoints);
                    _block.SetFloatArray(Ids.GlitchWeights, _weights);
                    binding.Renderer.SetPropertyBlock(_block, surface.SubmeshIndex);
                }
            }
        }

        private void ApplyLook()
        {
            var look = config.look;
            _material.SetColor(Ids.Accent, look.accent);
            _material.SetFloat(Ids.AlbedoTint, look.albedoTint);
            _material.SetFloat(Ids.AlphaCentre, look.alphaCentre);
            _material.SetFloat(Ids.AlphaEdge, look.alphaEdge);
            _material.SetFloat(Ids.FresnelPower, look.fresnelPower);
            _material.SetFloat(Ids.RimIntensity, look.rimIntensity);
            _material.SetFloat(Ids.ScanlineDensity, look.scanlineDensity);
            _material.SetFloat(Ids.ScanlineSpeed, look.scanlineSpeed);
            _material.SetFloat(Ids.ScanlineStrength, look.scanlineStrength);
            _material.SetFloat(Ids.ChromaticAmplitude, look.chromaticAmplitude);
            _material.SetFloat(Ids.VertexDisplacement, look.vertexDisplacement);
            _material.SetFloat(Ids.DisplacementBandSpeed, look.displacementBandSpeed);
            _material.SetFloat(Ids.TearThreshold, look.tearThreshold);
            _material.SetFloat(Ids.TearStrength, look.tearStrength);
            _material.SetFloat(Ids.FlickerDepth, look.flickerDepth);
            _material.SetFloat(Ids.ThermalHueShift, look.thermalHueShift);

            SetKeyword(KeywordDisplace, config.components.vertexDisplacement);
            SetKeyword(KeywordTear, config.components.tearBands);
            SetKeyword(KeywordChroma, config.components.chromaticSeparation);
        }

        private void SetKeyword(string keyword, bool enabled)
        {
            if (enabled) _material.EnableKeyword(keyword);
            else _material.DisableKeyword(keyword);
        }
    }
}
