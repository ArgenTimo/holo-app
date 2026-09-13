using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Presentation.Tests
{
    /// <summary>
    /// A skinned humanoid built in code: bone hierarchy, one box per bone rigidly skinned to it, capsules labelled by
    /// region. Copy of the core test helper (decision 0003: test helpers are duplicated per package).
    /// </summary>
    internal sealed class ProceduralHumanoid
    {
        private struct BoneSpec
        {
            public string Name;
            public string Parent;
            public Vector3 LocalPosition;
            public Vector3 SegmentEnd;
            public float Radius;
            public BodyRegion Region;
        }

        private static readonly BoneSpec[] Specs =
        {
            new BoneSpec { Name = "Hips", Parent = null, LocalPosition = new Vector3(0f, 0.95f, 0f), SegmentEnd = new Vector3(0f, 0.25f, 0f), Radius = 0.14f, Region = BodyRegion.Torso },
            new BoneSpec { Name = "Spine", Parent = "Hips", LocalPosition = new Vector3(0f, 0.25f, 0f), SegmentEnd = new Vector3(0f, 0.3f, 0f), Radius = 0.15f, Region = BodyRegion.Torso },
            new BoneSpec { Name = "Head", Parent = "Spine", LocalPosition = new Vector3(0f, 0.4f, 0f), SegmentEnd = new Vector3(0f, 0.15f, 0f), Radius = 0.1f, Region = BodyRegion.Head },
            new BoneSpec { Name = "LeftUpperArm", Parent = "Spine", LocalPosition = new Vector3(-0.2f, 0.25f, 0f), SegmentEnd = new Vector3(-0.28f, 0f, 0f), Radius = 0.05f, Region = BodyRegion.Arms },
            new BoneSpec { Name = "LeftLowerArm", Parent = "LeftUpperArm", LocalPosition = new Vector3(-0.28f, 0f, 0f), SegmentEnd = new Vector3(-0.26f, 0f, 0f), Radius = 0.045f, Region = BodyRegion.Arms },
            new BoneSpec { Name = "RightUpperArm", Parent = "Spine", LocalPosition = new Vector3(0.2f, 0.25f, 0f), SegmentEnd = new Vector3(0.28f, 0f, 0f), Radius = 0.05f, Region = BodyRegion.Arms },
            new BoneSpec { Name = "RightLowerArm", Parent = "RightUpperArm", LocalPosition = new Vector3(0.28f, 0f, 0f), SegmentEnd = new Vector3(0.26f, 0f, 0f), Radius = 0.045f, Region = BodyRegion.Arms },
            new BoneSpec { Name = "LeftUpperLeg", Parent = "Hips", LocalPosition = new Vector3(-0.1f, 0f, 0f), SegmentEnd = new Vector3(0f, -0.45f, 0f), Radius = 0.07f, Region = BodyRegion.Legs },
            new BoneSpec { Name = "LeftLowerLeg", Parent = "LeftUpperLeg", LocalPosition = new Vector3(0f, -0.45f, 0f), SegmentEnd = new Vector3(0f, -0.45f, 0f), Radius = 0.06f, Region = BodyRegion.Legs },
            new BoneSpec { Name = "RightUpperLeg", Parent = "Hips", LocalPosition = new Vector3(0.1f, 0f, 0f), SegmentEnd = new Vector3(0f, -0.45f, 0f), Radius = 0.07f, Region = BodyRegion.Legs },
            new BoneSpec { Name = "RightLowerLeg", Parent = "RightUpperLeg", LocalPosition = new Vector3(0f, -0.45f, 0f), SegmentEnd = new Vector3(0f, -0.45f, 0f), Radius = 0.06f, Region = BodyRegion.Legs },
        };

        private ProceduralHumanoid()
        {
        }

        public GameObject Root { get; private set; }
        public SkinnedMeshRenderer Renderer { get; private set; }
        public Material Material { get; private set; }
        public Texture2D Albedo { get; private set; }
        public IReadOnlyDictionary<string, Transform> Bones { get; private set; }
        public IReadOnlyList<BodyCapsule> Capsules { get; private set; }

        /// <summary>Top of the head above the feet, metres.</summary>
        public float TotalHeightM => 0.95f + 0.25f + 0.4f + 0.15f + 0.1f;

        public float ShoulderWidthM => 2f * (0.2f + 0.28f + 0.26f);

        public static ProceduralHumanoid Build(string name)
        {
            var humanoid = new ProceduralHumanoid { Root = new GameObject(name) };
            var bones = new Dictionary<string, Transform>();
            var ordered = new Transform[Specs.Length];
            var capsules = new List<BodyCapsule>();

            for (var i = 0; i < Specs.Length; i++)
            {
                var spec = Specs[i];
                var bone = new GameObject(spec.Name).transform;
                bone.SetParent(spec.Parent == null ? humanoid.Root.transform : bones[spec.Parent], false);
                bone.localPosition = spec.LocalPosition;
                bones.Add(spec.Name, bone);
                ordered[i] = bone;
                capsules.Add(new BodyCapsule(spec.Region, bone, Vector3.zero, spec.SegmentEnd, spec.Radius));
            }

            var body = new GameObject("Body");
            body.transform.SetParent(humanoid.Root.transform, false);

            humanoid.Albedo = new Texture2D(4, 4) { name = name + "_Albedo" };
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Hidden/InternalErrorShader");
            humanoid.Material = new Material(shader) { name = name + "_Material", mainTexture = humanoid.Albedo };

            humanoid.Renderer = body.AddComponent<SkinnedMeshRenderer>();
            humanoid.Renderer.sharedMesh = BuildMesh(name, ordered, humanoid.Root.transform);
            humanoid.Renderer.bones = ordered;
            humanoid.Renderer.rootBone = ordered[0];
            humanoid.Renderer.sharedMaterial = humanoid.Material;

            humanoid.Bones = bones;
            humanoid.Capsules = capsules;
            return humanoid;
        }

        public void Destroy()
        {
            if (Renderer != null && Renderer.sharedMesh != null) Object.DestroyImmediate(Renderer.sharedMesh);
            if (Root != null) Object.DestroyImmediate(Root);
            if (Material != null) Object.DestroyImmediate(Material);
            if (Albedo != null) Object.DestroyImmediate(Albedo);
        }

        private static Mesh BuildMesh(string name, Transform[] bones, Transform root)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var triangles = new List<int>();
            var bindposes = new Matrix4x4[bones.Length];

            for (var b = 0; b < bones.Length; b++)
            {
                var spec = Specs[b];
                bindposes[b] = bones[b].worldToLocalMatrix * root.localToWorldMatrix;

                var min = Vector3.Min(Vector3.zero, spec.SegmentEnd) - Vector3.one * spec.Radius;
                var max = Vector3.Max(Vector3.zero, spec.SegmentEnd) + Vector3.one * spec.Radius;
                var first = vertices.Count;
                for (var corner = 0; corner < 8; corner++)
                {
                    var local = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z);
                    vertices.Add(root.InverseTransformPoint(bones[b].TransformPoint(local)));
                    uvs.Add(new Vector2((corner & 1) == 0 ? 0f : 1f, (corner & 2) == 0 ? 0f : 1f));
                    weights.Add(new BoneWeight { boneIndex0 = b, weight0 = 1f });
                }

                int[] faces = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
                foreach (var index in faces) triangles.Add(first + index);
            }

            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = bindposes;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
