using System.Collections.Generic;
using System.Linq;
using Holostudio.Avatar.Core.Serialization;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.Avatar.Core.Tests
{
    // S0 exit criterion: a reference resolves through the contract to a stub avatar whose members are meaningful.
    // Also seeds T-CAP-1 (undeclared -> unreachable) and T-CAP-2 (second source, different capability set).
    public sealed class StubAvatarResolutionTests
    {
        private static readonly StubCharacter Posable = new StubCharacter("stub_posable",
            new[] { "casual", "formal" }, new[] { "stand", "sit" },
            Capabilities.PoseLibrary, Capabilities.FaceBlinkTexture);

        private static readonly StubCharacter Tinted = new StubCharacter("stub_tinted",
            new[] { "default" }, new[] { "stand", "sit" },
            Capabilities.MaterialSkinTint);

        private StubAvatarSource _source;

        [SetUp]
        public void SetUp() => _source = new StubAvatarSource(Posable, Tinted);

        [TearDown]
        public void TearDown() => _source.DisposeAll();

        private IAvatarInstance ResolveJson(string json)
        {
            var parsed = AvatarReferenceJson.Parse(json);
            Assert.IsTrue(parsed.IsValid, $"{parsed.Error} {parsed.Detail}");
            var resolved = _source.Resolve(parsed.Value);
            Assert.AreEqual(ResolveStatus.Resolved, resolved.Status);
            return resolved.Instance;
        }

        private static string Json(string character, string outfit, string pose, string extra = "") =>
            "{\"ref_version\":1,\"source\":\"stub\",\"character_id\":\"" + character + "\",\"outfit_id\":\"" + outfit +
            "\",\"pose_id\":\"" + pose + "\"" + extra + "}";

        [Test]
        public void Reference_from_json_resolves_to_an_instance_with_meaningful_members()
        {
            var avatar = ResolveJson(Json("stub_posable", "casual", "sit", ",\"future\":[1]"));

            Assert.AreEqual("stub_posable", avatar.Reference.Character.Value);
            Assert.IsNotNull(avatar.Root);
            Assert.AreEqual(AvatarActivity.None, avatar.Activity);
            Assert.AreEqual(AvatarFault.None, avatar.Fault);
            Assert.IsTrue(avatar.Capabilities.Has(Capabilities.PoseLibrary));
            Assert.IsFalse(avatar.Capabilities.Has(Capabilities.MaterialSkinTint));

            Assert.That(avatar.Outputs.Dimensions.TotalHeightM, Is.InRange(1.0f, 2.2f));
            Assert.That(avatar.Outputs.Dimensions.ShoulderWidthM, Is.GreaterThan(0.2f));
            CollectionAssert.AreEquivalent(
                new[] { BodyRegion.Head, BodyRegion.Torso, BodyRegion.Arms, BodyRegion.Legs },
                avatar.Outputs.Colliders.Select(c => c.Region).Distinct());
            Assert.IsTrue(avatar.Outputs.Colliders.All(c => c.Bone != null && c.RadiusM > 0f));
            Assert.IsTrue(avatar.Outputs.Colliders.All(c => c.Bone.IsChildOf(avatar.Root)));

            Assert.AreEqual(1, avatar.Surfaces.Count);
            var surface = avatar.Surfaces[0];
            var skinned = surface.Renderer as SkinnedMeshRenderer;
            Assert.IsNotNull(skinned);
            Assert.Greater(skinned.sharedMesh.vertexCount, 0);
            Assert.IsNotNull(surface.SourceMaterial);
            Assert.IsNotNull(surface.Albedo);
        }

        [Test]
        public void Resolution_failures_are_values_never_exceptions()
        {
            Assert.AreEqual(ResolveStatus.ContentUnavailable, _source.Resolve(null).Status);
            Assert.AreEqual(ResolveStatus.SourceMismatch, _source.Resolve(Reference("baked", "stub_posable", "casual", "stand")).Status);
            Assert.AreEqual(ResolveStatus.UnknownCharacter, _source.Resolve(Reference("stub", "nobody", "casual", "stand")).Status);
            Assert.AreEqual(ResolveStatus.UnknownOutfit, _source.Resolve(Reference("stub", "stub_posable", "swimwear", "stand")).Status);
            Assert.AreEqual(ResolveStatus.PoseRejected, _source.Resolve(Reference("stub", "stub_posable", "casual", "fly")).Status);
            Assert.IsNull(_source.Resolve(null).Instance);
        }

        [Test]
        public void Outfit_change_reports_changing_outfit_until_complete()
        {
            var avatar = ResolveJson(Json("stub_posable", "casual", "stand"));
            var observed = new List<AvatarActivity>();
            avatar.StateChanged += a => observed.Add(a.Activity);

            Assert.IsTrue(avatar.Reference.TryWithOutfit(new OutfitId("formal"), out var target));
            Assert.AreEqual(ApplyResult.Accepted, avatar.Apply(target));
            Assert.AreEqual(AvatarActivity.ChangingOutfit, avatar.Activity);

            _source.ControlFor(avatar).CompletePendingChange();

            CollectionAssert.AreEqual(new[] { AvatarActivity.ChangingOutfit, AvatarActivity.None }, observed);
            Assert.AreEqual("formal", avatar.Reference.Outfit.Value);
        }

        [Test]
        public void Pose_change_is_accepted_only_with_pose_library()
        {
            var posable = ResolveJson(Json("stub_posable", "casual", "stand"));
            posable.Reference.TryWithPose(new PoseId("sit"), out var sit);
            Assert.AreEqual(ApplyResult.Accepted, posable.Apply(sit));
            Assert.AreEqual(AvatarActivity.None, posable.Activity);

            var tinted = ResolveJson(Json("stub_tinted", "default", "stand"));
            tinted.Reference.TryWithPose(new PoseId("sit"), out var tintedSit);
            Assert.AreEqual(ApplyResult.Rejected, tinted.Apply(tintedSit));
            Assert.AreEqual("stand", tinted.Reference.Pose.Value);
        }

        [Test]
        public void Apply_distinguishes_unchanged_new_instance_and_read_only()
        {
            var avatar = ResolveJson(Json("stub_posable", "casual", "stand"));

            Assert.AreEqual(ApplyResult.Unchanged, avatar.Apply(avatar.Reference));
            Assert.AreEqual(ApplyResult.RequiresNewInstance, avatar.Apply(Reference("stub", "stub_tinted", "default", "stand")));
            Assert.AreEqual(ApplyResult.RequiresNewInstance, avatar.Apply(Reference("baked", "stub_posable", "casual", "stand")));

            var newer = AvatarReferenceJson.Parse(Json("stub_posable", "formal", "stand").Replace("\"ref_version\":1", "\"ref_version\":2")).Value;
            Assert.AreEqual(ApplyResult.Rejected, avatar.Apply(newer));
            Assert.AreEqual(ApplyResult.Rejected, avatar.Apply(null));
        }

        [Test]
        public void Undeclared_capability_makes_its_facet_unreachable()
        {
            var posable = ResolveJson(Json("stub_posable", "casual", "stand"));

            Assert.IsFalse(posable.TryGetFacet<IMaterialSkinTintFacet>(out var facet));
            Assert.IsNull(facet);
        }

        [Test]
        public void Declared_behavioral_capability_exposes_a_working_facet()
        {
            var tinted = ResolveJson(Json("stub_tinted", "default", "stand"));

            Assert.IsTrue(tinted.TryGetFacet<IMaterialSkinTintFacet>(out var tint));
            tint.Tint = 1.7f;
            Assert.AreEqual(1f, tint.Tint);
        }

        [Test]
        public void Consumer_code_runs_unchanged_across_different_capability_sets()
        {
            // The consumer below knows only the contract. Both characters pass through it without branching on type.
            foreach (var json in new[] { Json("stub_posable", "casual", "stand"), Json("stub_tinted", "default", "stand") })
            {
                var avatar = ResolveJson(json);
                var summary = DescribeForConsumer(avatar);
                Assert.Greater(summary.ColliderCount, 0);
                Assert.AreEqual(avatar.Capabilities.Has(Capabilities.PoseLibrary), summary.ShowsPosePicker);
                Assert.AreEqual(avatar.Capabilities.Has(Capabilities.MaterialSkinTint), summary.ShowsTintSlider);
            }
        }

        [Test]
        public void Texture_blink_moves_the_surface_uv_offset()
        {
            var avatar = ResolveJson(Json("stub_posable", "casual", "stand"));
            var open = avatar.Surfaces[0].AlbedoScaleOffset;

            _source.ControlFor(avatar).SetEyesClosed(true);

            Assert.AreNotEqual(open, avatar.Surfaces[0].AlbedoScaleOffset);
        }

        [Test]
        public void Reference_written_after_apply_keeps_members_from_the_original_document()
        {
            var avatar = ResolveJson(Json("stub_posable", "casual", "stand", ",\"from_newer_client\":{\"k\": 1.50}"));
            avatar.Reference.TryWithOutfit(new OutfitId("formal"), out var target);
            avatar.Apply(target);

            StringAssert.EndsWith(",\"from_newer_client\":{\"k\": 1.50}}", AvatarReferenceJson.Write(avatar.Reference));
        }

        [Test]
        public void Dispose_destroys_the_avatar_objects()
        {
            var avatar = ResolveJson(Json("stub_posable", "casual", "stand"));
            var root = avatar.Root.gameObject;

            avatar.Dispose();

            Assert.IsTrue(root == null);
            Assert.IsFalse(avatar.TryGetFacet<IMaterialSkinTintFacet>(out _));
        }

        private static AvatarReference Reference(string source, string character, string outfit, string pose) =>
            AvatarReference.Create(new AvatarSourceId(source), new CharacterId(character), new OutfitId(outfit), new PoseId(pose));

        private struct ConsumerSummary
        {
            public int ColliderCount;
            public bool ShowsPosePicker;
            public bool ShowsTintSlider;
        }

        private static ConsumerSummary DescribeForConsumer(IAvatarInstance avatar) => new ConsumerSummary
        {
            ColliderCount = avatar.Outputs.Colliders.Count,
            ShowsPosePicker = avatar.Capabilities.Has(Capabilities.PoseLibrary),
            ShowsTintSlider = avatar.TryGetFacet<IMaterialSkinTintFacet>(out _),
        };
    }
}
