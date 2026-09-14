using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.Avatar.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// A built baked character (03): one Humanoid skeleton, outfits as texture or mesh variants, a baked pose applied
    /// directly, procedural idle, texture blink and gaze. Materials are copied per instance so variants and blink never
    /// touch shared bundle assets.
    /// </summary>
    internal sealed class BakedAvatarInstance : IAvatarInstance
    {
        /// <summary>Minimum time the rebuild glitch covers a character switch.</summary>
        internal const float RebuildMaskSeconds = 0.4f;

        /// <summary>Minimum time the outfit glitch covers a variant swap.</summary>
        internal const float OutfitMaskSeconds = 0.35f;

        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        private readonly BakedCharacterContent _content;
        private readonly GameObject _root;
        private readonly GameObject _model;
        private readonly Animator _animator;
        private readonly HumanPoseHandler _poseHandler;
        private readonly Dictionary<string, Transform> _skeleton = new Dictionary<string, Transform>();
        private readonly List<Renderer> _baseRenderers;
        private readonly List<GameObject> _variantObjects = new List<GameObject>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private readonly Dictionary<Material, Texture> _originalAlbedo = new Dictionary<Material, Texture>();
        private readonly Dictionary<Material, Vector2> _originalOffset = new Dictionary<Material, Vector2>();
        private readonly List<BakedSurface> _surfaces = new List<BakedSurface>();
        private readonly ProceduralIdle _idle;
        private readonly GazeSolver _gaze;
        private readonly BlinkClock _blink;
        private readonly Transform _hips, _spine, _chest, _neck, _head, _leftEye, _rightEye;
        private readonly float[] _bindMuscles;
        private readonly Vector3 _bindBodyPosition;
        private readonly Quaternion _bindBodyRotation;
        private HumanPose _humanPose;
        private BakedPose _pose;
        private float _rebuildRemaining;
        private float _outfitRemaining;
        private bool _disposed;

        public BakedAvatarInstance(BakedCharacterContent content, AvatarReference reference)
        {
            _content = content ?? throw new ArgumentNullException(nameof(content));
            if (reference == null) throw new ArgumentNullException(nameof(reference));
            var definition = content.Definition;

            _root = new GameObject("Baked_" + reference.Character.Value);
            _model = Object.Instantiate(definition.prefab, _root.transform, false);
            _model.name = definition.prefab.name;
            _model.transform.localPosition = Vector3.zero;
            _model.transform.localRotation = Quaternion.identity;

            _animator = _model.GetComponentInChildren<Animator>();
            if (_animator == null || _animator.avatar == null || !_animator.avatar.isHuman)
            {
                DestroyObject(_root);
                throw new ArgumentException("prefab has no Humanoid avatar");
            }

            _animator.enabled = false; // baked poses are applied directly, never by an animator

            foreach (var bone in _model.GetComponentsInChildren<Transform>(true))
                if (!_skeleton.ContainsKey(bone.name)) _skeleton.Add(bone.name, bone);

            _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            _spine = _animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
            _neck = _animator.GetBoneTransform(HumanBodyBones.Neck);
            _head = _animator.GetBoneTransform(HumanBodyBones.Head);
            _leftEye = _animator.GetBoneTransform(HumanBodyBones.LeftEye);
            _rightEye = _animator.GetBoneTransform(HumanBodyBones.RightEye);

            _baseRenderers = _model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Cast<Renderer>().ToList();
            foreach (var renderer in _baseRenderers) OwnMaterials(renderer);

            Outputs = HumanoidCapsules.Build(_animator, _root.transform);

            _poseHandler = new HumanPoseHandler(_animator.avatar, _animator.transform);
            _poseHandler.GetHumanPose(ref _humanPose);
            _bindMuscles = (float[])_humanPose.muscles.Clone();
            _bindBodyPosition = _humanPose.bodyPosition;
            _bindBodyRotation = _humanPose.bodyRotation;

            var seed = StringComparer.Ordinal.GetHashCode(reference.Character.Value);
            _idle = new ProceduralIdle(definition.idle, seed);
            _gaze = new GazeSolver(definition.gaze);
            _blink = new BlinkClock(definition.blink, seed ^ 0x5bd1e995);

            Reference = reference;
            ApplyOutfit(reference.Outfit);
            SelectPose(reference.Pose);

            Activity = AvatarActivity.Rebuilding;
            _rebuildRemaining = RebuildMaskSeconds;

            _root.AddComponent<BakedAvatarDriver>().Attach(this);
        }

        public AvatarReference Reference { get; private set; }
        public ICapabilitySet Capabilities => _content.Capabilities;
        public Transform Root => _root.transform;
        public AvatarActivity Activity { get; private set; }
        public AvatarFault Fault { get; private set; }
        public event Action<IAvatarInstance> StateChanged;
        public DerivedOutputs Outputs { get; }
        public IReadOnlyList<IAvatarSurface> Surfaces => _surfaces;

        internal bool EyesClosed => _blink.EyesClosed;
        internal ProceduralIdle Idle => _idle;
        internal GazeSolver Gaze => _gaze;
        internal Animator Animator => _animator;

        public ApplyResult Apply(AvatarReference target)
        {
            if (_disposed || target == null) return ApplyResult.Rejected;
            if (target.Source != Reference.Source || target.Character != Reference.Character) return ApplyResult.RequiresNewInstance;
            if (target.IsReadOnly) return ApplyResult.Rejected;
            if (target.Outfit == Reference.Outfit && target.Pose == Reference.Pose && Nullable.Equals(target.Parameters, Reference.Parameters))
                return ApplyResult.Unchanged;
            if (!_content.CatalogOutfits.Contains(target.Outfit) || !BakedAvatarSource.AcceptsPose(_content, target.Pose))
                return ApplyResult.Rejected;

            var outfitChanged = target.Outfit != Reference.Outfit;
            if (outfitChanged)
            {
                try
                {
                    ApplyOutfit(target.Outfit);
                }
                catch (InvalidOperationException e)
                {
                    Debug.LogWarning($"[baked] {Reference.Character.Value}: outfit '{target.Outfit.Value}' failed: {e.Message}");
                    ApplyOutfit(Reference.Outfit);
                    return ApplyResult.Rejected;
                }

                Activity |= AvatarActivity.ChangingOutfit;
                _outfitRemaining = OutfitMaskSeconds;
            }

            if (target.Pose != Reference.Pose) SelectPose(target.Pose);
            Reference = target;
            StateChanged?.Invoke(this);
            return ApplyResult.Accepted;
        }

        public bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet
        {
            facet = null; // no behavioral capability is implemented for baked avatars
            return false;
        }

        /// <summary>One frame: masking timers, pose, idle layers, gaze and blink. Called by the driver; tests call it directly.</summary>
        internal void Tick(float deltaTime, Vector3? gazeTarget)
        {
            if (_disposed) return;
            deltaTime = Mathf.Max(0f, deltaTime);

            var previous = Activity;
            if (_rebuildRemaining > 0f && (_rebuildRemaining -= deltaTime) <= 0f) Activity &= ~AvatarActivity.Rebuilding;
            if (_outfitRemaining > 0f && (_outfitRemaining -= deltaTime) <= 0f) Activity &= ~AvatarActivity.ChangingOutfit;
            if (Activity != previous) StateChanged?.Invoke(this);

            ApplyBasePose();

            _idle.Tick(deltaTime);
            var root = _root.transform;
            RotateAround(_spine, root.right, _idle.Breathing * 0.5f);
            RotateAround(_chest, root.right, _idle.Breathing * 0.5f);
            RotateAround(_hips, root.forward, _idle.WeightShift);
            RotateAround(_head, root.up, _idle.HeadYaw);

            _gaze.Apply(root, _neck, _head, _leftEye, _rightEye, gazeTarget, deltaTime);

            if (_content.Capabilities.Has(Core.Capabilities.FaceBlinkTexture) && _blink.Tick(deltaTime)) ApplyBlink();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _poseHandler.Dispose();
            DestroyObject(_root);
            foreach (var material in _ownedMaterials) DestroyObject(material);
            _ownedMaterials.Clear();
        }

        private void ApplyBasePose()
        {
            if (_pose != null)
            {
                _humanPose.bodyPosition = _pose.bodyPosition;
                _humanPose.bodyRotation = _pose.bodyRotation;
                Array.Copy(_pose.muscles, _humanPose.muscles, _humanPose.muscles.Length);
            }
            else
            {
                _humanPose.bodyPosition = _bindBodyPosition;
                _humanPose.bodyRotation = _bindBodyRotation;
                Array.Copy(_bindMuscles, _humanPose.muscles, _humanPose.muscles.Length);
            }

            _poseHandler.SetHumanPose(ref _humanPose);
        }

        private void SelectPose(PoseId pose)
        {
            _pose = _content.PoseLibrary != null && _content.PoseLibrary.TryGet(pose.Value, out var baked) ? baked : null;
        }

        private void ApplyOutfit(OutfitId outfitId)
        {
            var outfit = _content.Definition.FindOutfit(outfitId.Value)
                         ?? throw new InvalidOperationException($"outfit '{outfitId.Value}' not in definition");

            foreach (var variant in _variantObjects) DestroyObject(variant);
            _variantObjects.Clear();

            var mesh = outfit.kind == BakedOutfitKind.Mesh;
            foreach (var renderer in _baseRenderers) renderer.enabled = !mesh;
            if (mesh) InstantiateMeshVariant(outfit.meshVariant);

            foreach (var material in _ownedMaterials)
                if (material != null) SetAlbedo(material, _originalAlbedo[material]);

            if (!mesh)
            {
                foreach (var textureOverride in outfit.textures)
                {
                    if (textureOverride == null || textureOverride.original == null) continue;
                    foreach (var material in _ownedMaterials)
                        if (material != null && _originalAlbedo[material] == textureOverride.original)
                            SetAlbedo(material, textureOverride.replacement);
                }
            }

            RebuildSurfaces();
            if (_content.Capabilities.Has(Core.Capabilities.FaceBlinkTexture)) ApplyBlink();
        }

        private void InstantiateMeshVariant(GameObject prefab)
        {
            if (prefab == null) throw new InvalidOperationException("mesh variant has no prefab");
            var instance = Object.Instantiate(prefab, _model.transform, false);
            try
            {
                foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var bones = new Transform[renderer.bones.Length];
                    for (var i = 0; i < bones.Length; i++)
                    {
                        var source = renderer.bones[i];
                        if (source == null || !_skeleton.TryGetValue(source.name, out bones[i]))
                            throw new InvalidOperationException($"mesh variant bone '{(source != null ? source.name : "null")}' is not in the skeleton");
                    }

                    renderer.bones = bones;
                    if (renderer.rootBone != null && _skeleton.TryGetValue(renderer.rootBone.name, out var rootBone)) renderer.rootBone = rootBone;
                    renderer.transform.SetParent(_model.transform, false);
                    OwnMaterials(renderer);
                    _variantObjects.Add(renderer.gameObject);
                }
            }
            finally
            {
                DestroyObject(instance);
            }

            if (_variantObjects.Count == 0) throw new InvalidOperationException("mesh variant contains no skinned mesh");
        }

        private void OwnMaterials(Renderer renderer)
        {
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < materials.Length; i++)
            {
                var source = materials[i];
                if (source == null) continue;
                var copy = new Material(source) { name = source.name + " (baked instance)" };
                _originalAlbedo[copy] = GetAlbedo(source);
                _originalOffset[copy] = GetOffset(source);
                _ownedMaterials.Add(copy);
                materials[i] = copy;
            }

            renderer.sharedMaterials = materials;
        }

        private void RebuildSurfaces()
        {
            _surfaces.Clear();
            var eyeAlbedo = _content.Definition.blink.authored ? _content.Definition.blink.eyeAlbedo : null;
            foreach (var renderer in _baseRenderers.Concat(_variantObjects.Select(v => v.GetComponent<Renderer>())))
            {
                if (renderer == null || !renderer.enabled) continue;
                var materials = renderer.sharedMaterials;
                for (var i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    var isEye = eyeAlbedo != null && _originalAlbedo.TryGetValue(materials[i], out var original) && original == eyeAlbedo;
                    _surfaces.Add(new BakedSurface(renderer, i, materials[i], isEye));
                }
            }
        }

        private void ApplyBlink()
        {
            var closed = _blink.EyesClosed ? _content.Definition.blink.closedOffset : Vector2.zero;
            foreach (var surface in _surfaces)
                if (surface.IsEye) SetOffset(surface.SourceMaterial, _originalOffset[surface.SourceMaterial] + closed);
        }

        private static void RotateAround(Transform bone, Vector3 axis, float degrees)
        {
            if (bone != null && degrees != 0f) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }

        internal static Texture GetAlbedo(Material material) =>
            material.HasProperty(BaseMap) ? material.GetTexture(BaseMap) : material.mainTexture;

        private static Vector2 GetOffset(Material material) =>
            material.HasProperty(BaseMap) ? material.GetTextureOffset(BaseMap) : material.mainTextureOffset;

        private static void SetAlbedo(Material material, Texture texture)
        {
            if (material.HasProperty(BaseMap)) material.SetTexture(BaseMap, texture);
            else material.mainTexture = texture;
        }

        private static void SetOffset(Material material, Vector2 offset)
        {
            if (material.HasProperty(BaseMap)) material.SetTextureOffset(BaseMap, offset);
            else material.mainTextureOffset = offset;
        }

        private static void DestroyObject(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }

        private sealed class BakedSurface : IAvatarSurface
        {
            public BakedSurface(Renderer renderer, int submeshIndex, Material material, bool isEye)
            {
                Renderer = renderer;
                SubmeshIndex = submeshIndex;
                SourceMaterial = material;
                IsEye = isEye;
            }

            public Renderer Renderer { get; }
            public int SubmeshIndex { get; }
            public Material SourceMaterial { get; }
            public bool IsEye { get; }
            public Texture Albedo => GetAlbedo(SourceMaterial);

            public Vector4 AlbedoScaleOffset
            {
                get
                {
                    var hasBaseMap = SourceMaterial.HasProperty(BaseMap);
                    var scale = hasBaseMap ? SourceMaterial.GetTextureScale(BaseMap) : SourceMaterial.mainTextureScale;
                    var offset = hasBaseMap ? SourceMaterial.GetTextureOffset(BaseMap) : SourceMaterial.mainTextureOffset;
                    return new Vector4(scale.x, scale.y, offset.x, offset.y);
                }
            }

            public Color BaseColor => SourceMaterial.HasProperty("_BaseColor") ? SourceMaterial.GetColor("_BaseColor") : Color.white;
        }
    }
}
