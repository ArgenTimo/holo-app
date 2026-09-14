using System.Collections.Generic;
using System.Linq;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Baked.Tests
{
    /// <summary>
    /// A procedural character with a real Humanoid avatar (AvatarBuilder), LODs, PBR maps and an eye region, built in
    /// code so baked avatars and import validation are testable without content. Feet at origin, facing +Z, metres.
    /// </summary>
    internal sealed class HumanoidFixture
    {
        private struct Bone
        {
            public HumanBodyBones Human;
            public string Parent;
            public Vector3 Local;
            public Vector3 Size;

            public Bone(HumanBodyBones human, string parent, Vector3 local, Vector3 size)
            {
                Human = human;
                Parent = parent;
                Local = local;
                Size = size;
            }

            public string Name => Human.ToString();
        }

        private static readonly Bone[] Bones =
        {
            new Bone(HumanBodyBones.Hips, null, new Vector3(0f, 0.95f, 0f), new Vector3(0.3f, 0.15f, 0.2f)),
            new Bone(HumanBodyBones.Spine, "Hips", new Vector3(0f, 0.12f, 0f), new Vector3(0.28f, 0.15f, 0.18f)),
            new Bone(HumanBodyBones.Chest, "Spine", new Vector3(0f, 0.15f, 0f), new Vector3(0.34f, 0.2f, 0.2f)),
            new Bone(HumanBodyBones.Neck, "Chest", new Vector3(0f, 0.22f, 0f), new Vector3(0.08f, 0.08f, 0.08f)),
            new Bone(HumanBodyBones.Head, "Neck", new Vector3(0f, 0.1f, 0f), new Vector3(0.18f, 0.22f, 0.2f)),
            new Bone(HumanBodyBones.LeftUpperArm, "Chest", new Vector3(-0.2f, 0.18f, 0f), new Vector3(0.26f, 0.08f, 0.08f)),
            new Bone(HumanBodyBones.LeftLowerArm, "LeftUpperArm", new Vector3(-0.28f, 0f, 0f), new Vector3(0.24f, 0.07f, 0.07f)),
            new Bone(HumanBodyBones.LeftHand, "LeftLowerArm", new Vector3(-0.26f, 0f, 0f), new Vector3(0.1f, 0.03f, 0.08f)),
            new Bone(HumanBodyBones.RightUpperArm, "Chest", new Vector3(0.2f, 0.18f, 0f), new Vector3(0.26f, 0.08f, 0.08f)),
            new Bone(HumanBodyBones.RightLowerArm, "RightUpperArm", new Vector3(0.28f, 0f, 0f), new Vector3(0.24f, 0.07f, 0.07f)),
            new Bone(HumanBodyBones.RightHand, "RightLowerArm", new Vector3(0.26f, 0f, 0f), new Vector3(0.1f, 0.03f, 0.08f)),
            new Bone(HumanBodyBones.LeftUpperLeg, "Hips", new Vector3(-0.1f, -0.05f, 0f), new Vector3(0.12f, 0.4f, 0.12f)),
            new Bone(HumanBodyBones.LeftLowerLeg, "LeftUpperLeg", new Vector3(0f, -0.42f, 0f), new Vector3(0.1f, 0.4f, 0.1f)),
            // Foot bone at y = 0.03 with a 0.06 m tall box: the sole touches y = 0 (feet at origin).
            new Bone(HumanBodyBones.LeftFoot, "LeftLowerLeg", new Vector3(0f, -0.45f, 0f), new Vector3(0.09f, 0.06f, 0.2f)),
            new Bone(HumanBodyBones.RightUpperLeg, "Hips", new Vector3(0.1f, -0.05f, 0f), new Vector3(0.12f, 0.4f, 0.12f)),
            new Bone(HumanBodyBones.RightLowerLeg, "RightUpperLeg", new Vector3(0f, -0.42f, 0f), new Vector3(0.1f, 0.4f, 0.1f)),
            new Bone(HumanBodyBones.RightFoot, "RightLowerLeg", new Vector3(0f, -0.45f, 0f), new Vector3(0.09f, 0.06f, 0.2f)),
        };

        private readonly List<Object> _owned = new List<Object>();

        public GameObject Prefab { get; private set; }
        public Texture2D BodyAlbedo { get; private set; }
        public Texture2D EyeAlbedo { get; private set; }
        public Texture2D AltAlbedo { get; private set; }
        public Material BodyMaterial { get; private set; }
        public Material EyeMaterial { get; private set; }
        public GameObject MeshVariant { get; private set; }

        public static HumanoidFixture Build(string name = "fixture")
        {
            var fixture = new HumanoidFixture();
            fixture.BodyAlbedo = fixture.Texture(name + "_body", 64);
            fixture.EyeAlbedo = fixture.Texture(name + "_eyes", 64);
            fixture.AltAlbedo = fixture.Texture(name + "_alt", 64);

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            fixture.BodyMaterial = fixture.Own(fixture.PbrMaterial(shader, name + "_body", fixture.BodyAlbedo));
            fixture.EyeMaterial = fixture.Own(fixture.PbrMaterial(shader, name + "_eyes", fixture.EyeAlbedo));

            fixture.Prefab = fixture.BuildCharacter(name, withLods: true, fixture.BodyMaterial, fixture.EyeMaterial);
            fixture.MeshVariant = fixture.BuildCharacter(name + "_dress", withLods: false, fixture.BodyMaterial);
            Object.DestroyImmediate(fixture.MeshVariant.GetComponent<Animator>());
            return fixture;
        }

        /// <summary>A definition that passes every machine-checked import rule and the recorded checks.</summary>
        public BakedCharacterDefinition CompleteDefinition(string characterId = "fixture")
        {
            var definition = Own(ScriptableObject.CreateInstance<BakedCharacterDefinition>());
            definition.characterId = characterId;
            definition.prefab = Prefab;
            definition.defaultPoseId = "pose_default";
            definition.outfits.Add(new BakedOutfit { outfitId = "casual", kind = BakedOutfitKind.Texture });
            definition.outfits.Add(new BakedOutfit
            {
                outfitId = "alt_colour",
                kind = BakedOutfitKind.Texture,
                textures = { new TextureOverride { original = BodyAlbedo, replacement = AltAlbedo } },
            });
            definition.outfits.Add(new BakedOutfit { outfitId = "dress", kind = BakedOutfitKind.Mesh, meshVariant = MeshVariant });
            definition.blink.authored = true;
            definition.blink.eyeAlbedo = EyeAlbedo;
            definition.blink.closedOffset = new Vector2(0f, 0.5f);
            definition.licence.source = "procedural test fixture";
            definition.licence.plan = "n/a";
            definition.licence.date = "2026-09-13";
            definition.licence.rightsSummary = "generated in code by the test suite";
            definition.validatedPoses.AddRange(new[] { "pose_a", "pose_b" });
            definition.albedoLightingChecked.confirmed = true;
            definition.albedoLightingChecked.by = "test";
            definition.albedoLightingChecked.date = "2026-09-13";
            return definition;
        }

        public BakedPoseLibrary PoseLibrary(params string[] poseIds)
        {
            var library = Own(ScriptableObject.CreateInstance<BakedPoseLibrary>());
            for (var i = 0; i < poseIds.Length; i++)
            {
                var pose = Own(ScriptableObject.CreateInstance<BakedPose>());
                pose.poseId = poseIds[i];
                pose.bodyPosition = new Vector3(0f, 1f, 0f);
                pose.bodyRotation = Quaternion.identity;
                pose.muscles = Enumerable.Repeat(0f, HumanTrait.MuscleCount).ToArray();
                pose.muscles[1] = 0.3f * (i + 1); // distinct per pose
                library.poses.Add(pose);
            }

            return library;
        }

        public static BakedCharacterContent Content(BakedCharacterDefinition definition, BakedPoseLibrary library,
            string[] outfits, string[] poses, params Capability[] capabilities) =>
            new BakedCharacterContent(definition, new CapabilitySet(capabilities),
                outfits.Select(o => new OutfitId(o)).ToList(), poses.Select(p => new PoseId(p)).ToList(), library);

        public void Destroy()
        {
            foreach (var owned in _owned) if (owned != null) Object.DestroyImmediate(owned);
            _owned.Clear();
        }

        private GameObject BuildCharacter(string name, bool withLods, params Material[] materials)
        {
            var root = new GameObject(name);
            Own(root);
            var transforms = new Dictionary<string, Transform>();
            foreach (var bone in Bones)
            {
                var transform = new GameObject(bone.Name).transform;
                transform.SetParent(bone.Parent == null ? root.transform : transforms[bone.Parent], false);
                transform.localPosition = bone.Local;
                transforms.Add(bone.Name, transform);
            }

            var boneArray = Bones.Select(b => transforms[b.Name]).ToArray();
            var lod0 = SkinnedBody(root, name + "_LOD0", boneArray, materials, subdivide: true);

            if (withLods)
            {
                var lod1 = SkinnedBody(root, name + "_LOD1", boneArray, materials, subdivide: false);
                var group = root.AddComponent<LODGroup>();
                group.SetLODs(new[] { new LOD(0.5f, new Renderer[] { lod0 }), new LOD(0.1f, new Renderer[] { lod1 }) });
            }

            var animator = root.AddComponent<Animator>();
            animator.avatar = Own(BuildAvatar(root, transforms));
            return root;
        }

        private SkinnedMeshRenderer SkinnedBody(GameObject root, string name, Transform[] bones, Material[] materials, bool subdivide)
        {
            var vertices = new List<Vector3>();
            var weights = new List<BoneWeight>();
            var uvs = new List<Vector2>();
            var submeshTriangles = materials.Select(_ => new List<int>()).ToArray();
            var bindposes = new Matrix4x4[bones.Length];

            for (var b = 0; b < bones.Length; b++)
            {
                bindposes[b] = bones[b].worldToLocalMatrix * root.transform.localToWorldMatrix;
                var size = Bones[b].Size;
                var submesh = Bones[b].Human == HumanBodyBones.Head && materials.Length > 1 ? 1 : 0;
                var first = vertices.Count;
                for (var corner = 0; corner < 8; corner++)
                {
                    var local = new Vector3((corner & 1) == 0 ? -size.x : size.x, (corner & 2) == 0 ? -size.y : size.y, (corner & 4) == 0 ? -size.z : size.z) * 0.5f;
                    vertices.Add(root.transform.InverseTransformPoint(bones[b].TransformPoint(local)));
                    weights.Add(new BoneWeight { boneIndex0 = b, weight0 = 1f });
                    uvs.Add(new Vector2(corner & 1, (corner & 2) >> 1));
                }

                int[] faces = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
                var repeat = subdivide ? 2 : 1; // LOD0 carries more triangles than LOD1
                for (var r = 0; r < repeat; r++)
                    foreach (var index in faces) submeshTriangles[submesh].Add(first + index);
            }

            var mesh = Own(new Mesh { name = name });
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = materials.Length;
            for (var i = 0; i < materials.Length; i++) mesh.SetTriangles(submeshTriangles[i], i);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = bindposes;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var body = new GameObject(name);
            body.transform.SetParent(root.transform, false);
            var renderer = body.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = bones;
            renderer.rootBone = bones[0];
            renderer.sharedMaterials = materials;
            renderer.localBounds = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(1.6f, 2f, 0.6f));
            renderer.updateWhenOffscreen = true;
            return renderer;
        }

        // Fully qualified: inside Holostudio.Avatar.* the name Avatar resolves to the namespace.
        private static UnityEngine.Avatar BuildAvatar(GameObject root, Dictionary<string, Transform> transforms)
        {
            var description = new HumanDescription
            {
                human = Bones.Select(b => new HumanBone
                {
                    humanName = HumanTrait.BoneName[(int)b.Human],
                    boneName = b.Name,
                    limit = new HumanLimit { useDefaultValues = true },
                }).ToArray(),
                skeleton = root.GetComponentsInChildren<Transform>(true).Select(t => new SkeletonBone
                {
                    name = t.name,
                    position = t.localPosition,
                    rotation = t.localRotation,
                    scale = t.localScale,
                }).ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };

            var avatar = AvatarBuilder.BuildHumanAvatar(root, description);
            avatar.name = root.name + "_Avatar";
            return avatar;
        }

        private Material PbrMaterial(Shader shader, string name, Texture2D albedo)
        {
            var material = new Material(shader) { name = name };
            material.SetTexture("_BaseMap", albedo);
            material.SetTexture("_BumpMap", Texture(name + "_normal", 16));
            material.SetTexture("_MetallicGlossMap", Texture(name + "_metallic", 16));
            return material;
        }

        private Texture2D Texture(string name, int size) => Own(new Texture2D(size, size) { name = name });

        private T Own<T>(T obj) where T : Object
        {
            _owned.Add(obj);
            return obj;
        }
    }
}
