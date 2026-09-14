using System.Linq;
using Holostudio.Avatar.Baked.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Holostudio.Avatar.Baked.Tests
{
    // 03 §3.8 import validation: the complete fixture passes, and each rule fails on its own defect.
    public sealed class BakedImportValidatorTests
    {
        private static readonly string[] AvailablePoses = { "pose_a", "pose_b" };
        private HumanoidFixture _fixture;
        private BakedCharacterDefinition _definition;

        [SetUp]
        public void SetUp()
        {
            _fixture = HumanoidFixture.Build();
            _definition = _fixture.CompleteDefinition();
        }

        [TearDown]
        public void TearDown() => _fixture.Destroy();

        private ImportReport Validate() => BakedImportValidator.Validate(_definition, AvailablePoses);

        private void AssertOnlyFails(string rule)
        {
            var report = Validate();
            Assert.IsFalse(report[rule].Passed, report.ToString());
            CollectionAssert.AreEqual(new[] { rule }, report.Results.Where(r => !r.Passed).Select(r => r.Rule), report.ToString());
        }

        [Test]
        public void Complete_character_passes_every_rule()
        {
            var report = Validate();

            Assert.IsTrue(report.Passed, report.ToString());
            CollectionAssert.AreEquivalent(
                new[] { "SKELETON_HUMANOID", "TRI_BUDGET", "LOD_CHAIN", "NO_BAKED_LIGHT", "PBR_SEPARATE", "SCALE_METRIC", "BLINK_PRESENT", "POSE_VALIDATED", "LICENCE_DECLARED", "TEXTURE_BUDGET" },
                report.Results.Select(r => r.Rule));
        }

        [Test]
        public void Non_humanoid_skeleton_fails()
        {
            _fixture.Prefab.GetComponent<Animator>().avatar = null;
            Assert.IsFalse(Validate()["SKELETON_HUMANOID"].Passed);
        }

        [Test]
        public void Top_lod_over_triangle_budget_fails()
        {
            var renderer = _fixture.Prefab.GetComponent<LODGroup>().GetLODs()[0].renderers[0] as SkinnedMeshRenderer;
            var mesh = renderer.sharedMesh;
            var triangles = mesh.GetTriangles(0);
            mesh.SetTriangles(Enumerable.Range(0, BakedImportValidator.TriangleBudget + 1).SelectMany(_ => triangles.Take(3)).ToArray(), 0);

            AssertOnlyFails("TRI_BUDGET");
        }

        [Test]
        public void Missing_lod_chain_fails()
        {
            var group = _fixture.Prefab.GetComponent<LODGroup>();
            group.SetLODs(new[] { group.GetLODs()[0] });

            AssertOnlyFails("LOD_CHAIN");
        }

        [Test]
        public void Albedo_lighting_check_must_be_recorded()
        {
            _definition.albedoLightingChecked.by = "";
            AssertOnlyFails("NO_BAKED_LIGHT");
        }

        [Test]
        public void Missing_normal_map_fails()
        {
            _fixture.BodyMaterial.SetTexture("_BumpMap", null);
            AssertOnlyFails("PBR_SEPARATE");
        }

        [Test]
        public void Feet_above_origin_fail()
        {
            _fixture.Prefab.GetComponent<Animator>().transform.Find("Hips").localPosition += Vector3.up * 0.2f;
            Assert.IsFalse(Validate()["SCALE_METRIC"].Passed);
        }

        [Test]
        public void Centimetre_scale_fails()
        {
            foreach (Transform child in _fixture.Prefab.transform) child.localScale = Vector3.one * 100f;
            _fixture.Prefab.transform.Find("Hips").localPosition *= 100f;
            Assert.IsFalse(Validate()["SCALE_METRIC"].Passed);
        }

        [Test]
        public void Character_facing_minus_z_fails()
        {
            var hips = _fixture.Prefab.transform.Find("Hips");
            hips.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var result = Validate()["SCALE_METRIC"];
            Assert.IsFalse(result.Passed);
            StringAssert.Contains("+Z", result.Detail);
        }

        [Test]
        public void Unauthored_blink_fails()
        {
            _definition.blink.authored = false;
            AssertOnlyFails("BLINK_PRESENT");
        }

        [Test]
        public void Blink_texture_not_used_by_the_model_fails()
        {
            _definition.blink.eyeAlbedo = _fixture.AltAlbedo;
            AssertOnlyFails("BLINK_PRESENT");
        }

        [Test]
        public void Pose_not_visually_validated_fails_and_names_it()
        {
            _definition.validatedPoses.Remove("pose_b");
            AssertOnlyFails("POSE_VALIDATED");
            StringAssert.Contains("pose_b", Validate()["POSE_VALIDATED"].Detail);
        }

        [Test]
        public void Incomplete_licence_declaration_fails()
        {
            _definition.licence.rightsSummary = " ";
            AssertOnlyFails("LICENCE_DECLARED");
        }

        [Test]
        public void Oversized_texture_fails()
        {
            _fixture.AltAlbedo.Reinitialize(4096, 16);
            AssertOnlyFails("TEXTURE_BUDGET");
        }
    }
}
