using System.Collections.Generic;
using System.Linq;
using Holostudio.Avatar.Core;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.Avatar.Baked.Tests
{
    // 03: baked avatars — source refusals, outfits (§3.4), baked poses (§3.5), idle and gaze (§3.6), blink (§3.7).
    public sealed class BakedAvatarTests
    {
        private const float Dt = 1f / 30f;
        private HumanoidFixture _fixture;
        private BakedCharacterDefinition _definition;
        private BakedPoseLibrary _library;
        private readonly List<IAvatarInstance> _instances = new List<IAvatarInstance>();
        private readonly List<string> _diagnostics = new List<string>();

        private static readonly string[] Outfits = { "casual", "alt_colour", "dress" };
        private static readonly string[] Poses = { "pose_a", "pose_b" };

        [SetUp]
        public void SetUp()
        {
            _fixture = HumanoidFixture.Build();
            _definition = _fixture.CompleteDefinition();
            _library = _fixture.PoseLibrary(Poses);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var instance in _instances) instance.Dispose();
            _instances.Clear();
            _diagnostics.Clear();
            _fixture.Destroy();
        }

        private sealed class Provider : IBakedContentProvider
        {
            private readonly BakedCharacterContent _content;
            public Provider(BakedCharacterContent content) => _content = content;

            public bool TryGet(CharacterId character, out BakedCharacterContent content)
            {
                content = character.Value == _content.Definition.characterId ? _content : null;
                return content != null;
            }
        }

        private BakedCharacterContent Content(params Capability[] capabilities) =>
            HumanoidFixture.Content(_definition, _library, Outfits, Poses, capabilities);

        private static readonly Capability[] Full = { Capabilities.GarmentBakedSets, Capabilities.FaceBlinkTexture, Capabilities.PoseLibrary };

        private ResolveResult Resolve(BakedCharacterContent content, string outfit = "casual", string pose = "pose_a", string character = "fixture", string source = "baked")
        {
            var result = new BakedAvatarSource(new Provider(content), _diagnostics.Add)
                .Resolve(AvatarReference.Create(new AvatarSourceId(source), new CharacterId(character), new OutfitId(outfit), new PoseId(pose)));
            if (result.IsResolved) _instances.Add(result.Instance);
            return result;
        }

        private BakedAvatarInstance Build(params Capability[] capabilities)
        {
            var source = new BakedAvatarSource(new Provider(Content(capabilities.Length == 0 ? Full : capabilities)), _diagnostics.Add);
            var reference = AvatarReference.Create(BakedAvatarSource.SourceId, new CharacterId("fixture"), new OutfitId("casual"), new PoseId("pose_a"));
            Assert.IsTrue(source.TryBuild(reference, out var instance, out var status), $"{status}: {string.Join("; ", _diagnostics)}");
            _instances.Add(instance);
            return instance;
        }

        private static void Run(BakedAvatarInstance avatar, float seconds, Vector3? gaze = null)
        {
            for (var t = 0f; t < seconds; t += Dt) avatar.Tick(Dt, gaze);
        }

        [Test]
        public void Declaring_skin_tint_makes_a_baked_character_unavailable_rather_than_half_working()
        {
            var result = Resolve(Content(Capabilities.GarmentBakedSets, Capabilities.PoseLibrary, Capabilities.MaterialSkinTint));

            Assert.AreEqual(ResolveStatus.ContentUnavailable, result.Status);
            StringAssert.Contains(Capabilities.MaterialSkinTint.Id, _diagnostics.Single());
        }

        [Test]
        public void Declaring_blink_without_an_authored_region_is_refused()
        {
            _definition.blink.authored = false;

            Assert.AreEqual(ResolveStatus.ContentUnavailable, Resolve(Content(Full)).Status);
        }

        [Test]
        public void Declaring_pose_library_without_the_poses_is_refused()
        {
            var content = HumanoidFixture.Content(_definition, _fixture.PoseLibrary("pose_a"), Outfits, Poses, Full);

            Assert.AreEqual(ResolveStatus.ContentUnavailable, Resolve(content).Status);
        }

        [Test]
        public void Catalog_outfit_missing_from_the_definition_is_refused()
        {
            var content = HumanoidFixture.Content(_definition, _library, new[] { "casual", "swimwear" }, Poses, Full);

            Assert.AreEqual(ResolveStatus.ContentUnavailable, Resolve(content).Status);
        }

        [Test]
        public void Reference_errors_are_reported_as_statuses()
        {
            Assert.AreEqual(ResolveStatus.SourceMismatch, Resolve(Content(Full), source: "editor").Status);
            Assert.AreEqual(ResolveStatus.UnknownCharacter, Resolve(Content(Full), character: "nobody").Status);
            Assert.AreEqual(ResolveStatus.UnknownOutfit, Resolve(HumanoidFixture.Content(_definition, _library, new[] { "casual" }, Poses, Full), outfit: "dress").Status);
            Assert.AreEqual(ResolveStatus.PoseRejected, Resolve(Content(Full), pose: "pose_unknown").Status);
        }

        [Test]
        public void Without_pose_library_only_the_default_pose_is_accepted()
        {
            var content = Content(Capabilities.GarmentBakedSets, Capabilities.FaceBlinkTexture);

            Assert.AreEqual(ResolveStatus.PoseRejected, Resolve(content, pose: "pose_a").Status);
            Assert.AreEqual(ResolveStatus.Resolved, Resolve(content, pose: "pose_default").Status);
        }

        [Test]
        public void New_instance_is_rebuilding_until_the_mask_time_passes()
        {
            var avatar = Build();
            var changes = new List<AvatarActivity>();
            avatar.StateChanged += a => changes.Add(a.Activity);

            Assert.AreEqual(AvatarActivity.Rebuilding, avatar.Activity);
            Run(avatar, BakedAvatarInstance.RebuildMaskSeconds + Dt);

            Assert.AreEqual(AvatarActivity.None, avatar.Activity);
            CollectionAssert.AreEqual(new[] { AvatarActivity.None }, changes);
        }

        [Test]
        public void Outputs_report_dimensions_in_metres_and_capsules_for_every_region()
        {
            var avatar = Build();

            Assert.That(avatar.Outputs.Dimensions.TotalHeightM, Is.InRange(1.5f, 2.0f));
            Assert.That(avatar.Outputs.Dimensions.ShoulderWidthM, Is.InRange(0.3f, 0.6f));
            CollectionAssert.AreEquivalent(new[] { BodyRegion.Head, BodyRegion.Torso, BodyRegion.Arms, BodyRegion.Legs },
                avatar.Outputs.Colliders.Select(c => c.Region).Distinct());
        }

        [Test]
        public void Texture_outfit_swaps_albedo_on_instance_materials_only_and_masks_the_swap()
        {
            var avatar = Build();
            Run(avatar, BakedAvatarInstance.RebuildMaskSeconds + Dt);

            Assert.IsTrue(avatar.Reference.TryWithOutfit(new OutfitId("alt_colour"), out var target));
            Assert.AreEqual(ApplyResult.Accepted, avatar.Apply(target));

            Assert.AreEqual(AvatarActivity.ChangingOutfit, avatar.Activity);
            Assert.IsTrue(avatar.Surfaces.Any(s => s.Albedo == _fixture.AltAlbedo));
            Assert.AreSame(_fixture.BodyAlbedo, _fixture.BodyMaterial.GetTexture("_BaseMap"), "shared material must not change");

            Run(avatar, BakedAvatarInstance.OutfitMaskSeconds + Dt);
            Assert.AreEqual(AvatarActivity.None, avatar.Activity);
        }

        [Test]
        public void Mesh_outfit_replaces_the_body_with_a_variant_bound_to_the_same_skeleton()
        {
            var avatar = Build();
            var baseRenderers = avatar.Surfaces.Select(s => s.Renderer).Distinct().ToList();

            avatar.Reference.TryWithOutfit(new OutfitId("dress"), out var target);
            Assert.AreEqual(ApplyResult.Accepted, avatar.Apply(target));

            Assert.IsTrue(baseRenderers.All(r => !r.enabled));
            var variant = avatar.Surfaces.Select(s => s.Renderer).OfType<SkinnedMeshRenderer>().Distinct().Single();
            Assert.IsTrue(variant.enabled);
            Assert.IsTrue(variant.bones.All(b => b != null && b.IsChildOf(avatar.Root)), "variant bones must be the character's own skeleton");

            avatar.Reference.TryWithOutfit(new OutfitId("casual"), out var back);
            avatar.Apply(back);
            Assert.IsTrue(baseRenderers.All(r => r.enabled));
            Assert.IsTrue(variant == null, "previous variant destroyed");
        }

        [Test]
        public void Baked_pose_is_applied_directly_through_muscle_space()
        {
            _definition.idle.breathingDegrees = 0f;
            _definition.idle.weightShiftDegrees = 0f;
            _definition.idle.headTurnDegrees = 0f;
            _definition.gaze.enabled = false;
            var avatar = Build();

            avatar.Reference.TryWithPose(new PoseId("pose_b"), out var target);
            Assert.AreEqual(ApplyResult.Accepted, avatar.Apply(target));
            Assert.AreEqual(AvatarActivity.Rebuilding, avatar.Activity, "a pose change is not an outfit change");
            avatar.Tick(Dt, null);

            var handler = new HumanPoseHandler(avatar.Animator.avatar, avatar.Animator.transform);
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            handler.Dispose();

            _library.TryGet("pose_b", out var expected);
            Assert.AreEqual(expected.muscles[1], pose.muscles[1], 0.02f);
        }

        [Test]
        public void Idle_layers_move_the_body_continuously_and_deterministically()
        {
            _definition.gaze.enabled = false;
            var first = Build();
            var chest = first.Animator.GetBoneTransform(HumanBodyBones.Chest);

            var rotations = new List<Quaternion>();
            for (var i = 0; i < 60; i++)
            {
                first.Tick(Dt, null);
                rotations.Add(chest.rotation);
            }

            // Per-frame change is a few hundredths of a degree, below Quaternion.Angle's resolution; measure the swing
            // over the window against the first frame instead.
            var swing = rotations.Max(r => Quaternion.Angle(r, rotations[0]));
            Assert.Greater(swing, 0.3f, "breathing moves the chest");
            Assert.Less(swing, 10f, "idle stays low amplitude");

            var second = Build();
            var secondChest = second.Animator.GetBoneTransform(HumanBodyBones.Chest);
            for (var i = 0; i < 60; i++) second.Tick(Dt, null);
            Assert.Less(Quaternion.Angle(rotations[59], secondChest.rotation), 0.01f, "same character, same idle");
        }

        [Test]
        public void Gaze_turns_the_head_toward_the_camera_and_releases_when_behind()
        {
            _definition.idle.headTurnDegrees = 0f;
            _definition.idle.breathingDegrees = 0f;
            _definition.idle.weightShiftDegrees = 0f;
            var avatar = Build();
            var head = avatar.Animator.GetBoneTransform(HumanBodyBones.Head);

            Run(avatar, 1f, null);
            var neutralForward = head.forward;

            Run(avatar, 2f, head.position + new Vector3(2f, 0f, 2f));
            Assert.Greater(Vector3.SignedAngle(neutralForward, head.forward, Vector3.up), 10f, "head turns to the right-hand camera");
            Assert.LessOrEqual(avatar.Gaze.Yaw, _definition.gaze.maxYawDegrees + 0.01f);

            Run(avatar, 3f, head.position + new Vector3(0f, 0f, -3f));
            Assert.Less(avatar.Gaze.Weight, 0.05f, "a camera behind the character releases the gaze");
        }

        [Test]
        public void Declared_blink_closes_the_eyes_through_the_eye_material_offset()
        {
            _definition.blink.intervalSeconds = new Vector2(0.2f, 0.3f);
            var avatar = Build();
            // One eye surface per LOD: every LOD must blink, or the eyes would stay open at distance.
            var eyes = avatar.Surfaces.Where(s => s.Albedo == _fixture.EyeAlbedo).ToList();
            var bodies = avatar.Surfaces.Where(s => s.Albedo == _fixture.BodyAlbedo).ToList();
            Assert.AreEqual(2, eyes.Count, "fixture has two LODs");
            var openOffsets = eyes.Select(e => e.AlbedoScaleOffset.w).ToList();

            var sawClosed = false;
            for (var t = 0f; t < 1f; t += Dt)
            {
                avatar.Tick(Dt, null);
                if (!avatar.EyesClosed) continue;
                sawClosed = true;
                for (var i = 0; i < eyes.Count; i++)
                    Assert.AreEqual(openOffsets[i] + 0.5f, eyes[i].AlbedoScaleOffset.w, 1e-4f, $"eye surface {i}");
                foreach (var body in bodies)
                    Assert.AreEqual(0f, body.AlbedoScaleOffset.w, 1e-4f, "only the eye material blinks");
            }

            Assert.IsTrue(sawClosed);
        }

        [Test]
        public void Undeclared_blink_never_moves_the_eyes()
        {
            _definition.blink.intervalSeconds = new Vector2(0.1f, 0.1f);
            var avatar = Build(Capabilities.GarmentBakedSets, Capabilities.PoseLibrary);
            var eyes = avatar.Surfaces.Where(s => s.Albedo == _fixture.EyeAlbedo).ToList();
            var start = eyes.Select(e => e.AlbedoScaleOffset).ToList();

            Run(avatar, 1f);

            CollectionAssert.AreEqual(start, eyes.Select(e => e.AlbedoScaleOffset));
        }

        [Test]
        public void Baked_avatar_exposes_no_facets()
        {
            Assert.IsFalse(Build().TryGetFacet<IMaterialSkinTintFacet>(out _));
        }

        [Test]
        public void Apply_follows_the_contract_results()
        {
            var avatar = Build();

            Assert.AreEqual(ApplyResult.Unchanged, avatar.Apply(avatar.Reference));
            Assert.AreEqual(ApplyResult.RequiresNewInstance, avatar.Apply(AvatarReference.Create(BakedAvatarSource.SourceId, new CharacterId("other"), new OutfitId("casual"), new PoseId("pose_a"))));
            avatar.Reference.TryWithPose(new PoseId("pose_unknown"), out var badPose);
            Assert.AreEqual(ApplyResult.Rejected, avatar.Apply(badPose));
            Assert.AreEqual(ApplyResult.Rejected, avatar.Apply(null));
        }

        [Test]
        public void Dispose_destroys_the_character_and_its_instance_materials()
        {
            var avatar = Build();
            var root = avatar.Root.gameObject;
            var material = avatar.Surfaces[0].SourceMaterial;

            avatar.Dispose();
            _instances.Remove(avatar);

            Assert.IsTrue(root == null);
            Assert.IsTrue(material == null);
            Assert.IsNotNull(_fixture.BodyMaterial, "shared materials survive");
        }
    }
}
