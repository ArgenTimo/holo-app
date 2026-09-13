using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.App.Dev
{
    /// <summary>
    /// Development-only avatar source over any rigged Humanoid model (a free test character). Exists so the
    /// presentation layer can be judged on a real mesh before avatar.baked exists (11 §11.3). Never ships as content.
    /// </summary>
    public sealed class DevHumanoidAvatar : IAvatarInstance
    {
        private static readonly AvatarSourceId DevSource = new AvatarSourceId("dev");

        private struct CapsuleSpec
        {
            public HumanBodyBones From;
            public HumanBodyBones To;
            public BodyRegion Region;
            public float RadiusAt170;
        }

        private static readonly CapsuleSpec[] Specs =
        {
            new CapsuleSpec { From = HumanBodyBones.Hips, To = HumanBodyBones.Spine, Region = BodyRegion.Torso, RadiusAt170 = 0.14f },
            new CapsuleSpec { From = HumanBodyBones.Spine, To = HumanBodyBones.Chest, Region = BodyRegion.Torso, RadiusAt170 = 0.13f },
            new CapsuleSpec { From = HumanBodyBones.Chest, To = HumanBodyBones.Neck, Region = BodyRegion.Torso, RadiusAt170 = 0.14f },
            new CapsuleSpec { From = HumanBodyBones.LeftUpperArm, To = HumanBodyBones.LeftLowerArm, Region = BodyRegion.Arms, RadiusAt170 = 0.05f },
            new CapsuleSpec { From = HumanBodyBones.LeftLowerArm, To = HumanBodyBones.LeftHand, Region = BodyRegion.Arms, RadiusAt170 = 0.04f },
            new CapsuleSpec { From = HumanBodyBones.RightUpperArm, To = HumanBodyBones.RightLowerArm, Region = BodyRegion.Arms, RadiusAt170 = 0.05f },
            new CapsuleSpec { From = HumanBodyBones.RightLowerArm, To = HumanBodyBones.RightHand, Region = BodyRegion.Arms, RadiusAt170 = 0.04f },
            new CapsuleSpec { From = HumanBodyBones.LeftUpperLeg, To = HumanBodyBones.LeftLowerLeg, Region = BodyRegion.Legs, RadiusAt170 = 0.075f },
            new CapsuleSpec { From = HumanBodyBones.LeftLowerLeg, To = HumanBodyBones.LeftFoot, Region = BodyRegion.Legs, RadiusAt170 = 0.055f },
            new CapsuleSpec { From = HumanBodyBones.RightUpperLeg, To = HumanBodyBones.RightLowerLeg, Region = BodyRegion.Legs, RadiusAt170 = 0.075f },
            new CapsuleSpec { From = HumanBodyBones.RightLowerLeg, To = HumanBodyBones.RightFoot, Region = BodyRegion.Legs, RadiusAt170 = 0.055f },
        };

        private readonly GameObject _root;
        private readonly List<IAvatarSurface> _surfaces = new List<IAvatarSurface>();
        private AvatarActivity _activity;

        public DevHumanoidAvatar(GameObject character, string characterId)
        {
            _root = character != null ? character : throw new ArgumentNullException(nameof(character));
            var animator = character.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
                throw new ArgumentException("test character needs a Humanoid Animator", nameof(character));

            foreach (var renderer in character.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var materials = renderer.sharedMaterials;
                for (var i = 0; i < materials.Length; i++) _surfaces.Add(new MaterialSurface(renderer, i, materials[i]));
            }

            Reference = AvatarReference.Create(DevSource, new CharacterId(characterId), new OutfitId("default"), new PoseId("idle"));
            Outputs = BuildOutputs(animator, character.transform);
        }

        public AvatarReference Reference { get; }
        public ICapabilitySet Capabilities => CapabilitySet.Empty;
        public Transform Root => _root.transform;
        public AvatarFault Fault => AvatarFault.None;
        public event Action<IAvatarInstance> StateChanged;
        public DerivedOutputs Outputs { get; }
        public IReadOnlyList<IAvatarSurface> Surfaces => _surfaces;

        public AvatarActivity Activity
        {
            get => _activity;
            set
            {
                if (_activity == value) return;
                _activity = value;
                StateChanged?.Invoke(this);
            }
        }

        public ApplyResult Apply(AvatarReference target) =>
            target != null && target.Outfit == Reference.Outfit && target.Pose == Reference.Pose ? ApplyResult.Unchanged : ApplyResult.Rejected;

        public bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet
        {
            facet = null;
            return false;
        }

        public void Dispose()
        {
            if (_root == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
            else UnityEngine.Object.DestroyImmediate(_root);
        }

        private static DerivedOutputs BuildOutputs(Animator animator, Transform root)
        {
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var leftShoulder = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var headTop = head.position + root.up * 0.12f * root.lossyScale.y;
            var height = Mathf.Max(0.1f, root.InverseTransformPoint(headTop).y);
            var shoulders = Vector3.Distance(root.InverseTransformPoint(leftShoulder.position), root.InverseTransformPoint(rightShoulder.position));
            var scale = height / 1.7f;

            var capsules = new List<BodyCapsule>();
            foreach (var spec in Specs)
            {
                var from = animator.GetBoneTransform(spec.From);
                var to = animator.GetBoneTransform(spec.To);
                if (from == null || to == null) continue;
                capsules.Add(new BodyCapsule(spec.Region, from, Vector3.zero, from.InverseTransformPoint(to.position),
                    spec.RadiusAt170 * scale / Mathf.Max(1e-4f, from.lossyScale.x / root.lossyScale.x)));
            }

            capsules.Add(new BodyCapsule(BodyRegion.Head, head, Vector3.zero, head.InverseTransformPoint(headTop - root.up * 0.08f * scale),
                0.11f * scale));
            return new DerivedOutputs(new AvatarDimensions(height, shoulders), capsules);
        }

        private sealed class MaterialSurface : IAvatarSurface
        {
            private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
            private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

            public MaterialSurface(Renderer renderer, int submesh, Material material)
            {
                Renderer = renderer;
                SubmeshIndex = submesh;
                SourceMaterial = material;
            }

            public Renderer Renderer { get; }
            public int SubmeshIndex { get; }
            public Material SourceMaterial { get; }

            public Texture Albedo => SourceMaterial == null ? null
                : SourceMaterial.HasProperty(BaseMap) ? SourceMaterial.GetTexture(BaseMap) : SourceMaterial.mainTexture;

            public Vector4 AlbedoScaleOffset
            {
                get
                {
                    if (SourceMaterial == null || !SourceMaterial.HasProperty(BaseMap)) return new Vector4(1f, 1f, 0f, 0f);
                    var scale = SourceMaterial.GetTextureScale(BaseMap);
                    var offset = SourceMaterial.GetTextureOffset(BaseMap);
                    return new Vector4(scale.x, scale.y, offset.x, offset.y);
                }
            }

            public Color BaseColor => SourceMaterial != null && SourceMaterial.HasProperty(BaseColorId) ? SourceMaterial.GetColor(BaseColorId) : Color.white;
        }
    }
}
