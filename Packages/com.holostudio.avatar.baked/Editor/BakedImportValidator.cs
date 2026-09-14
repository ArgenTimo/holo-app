using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Holostudio.Avatar.Baked.Editor
{
    /// <summary>Result of one import rule.</summary>
    public readonly struct ImportRuleResult
    {
        public ImportRuleResult(string rule, bool passed, string detail)
        {
            Rule = rule;
            Passed = passed;
            Detail = detail;
        }

        public string Rule { get; }
        public bool Passed { get; }
        public string Detail { get; }

        public override string ToString() => $"{(Passed ? "PASS" : "FAIL")} {Rule}: {Detail}";
    }

    public sealed class ImportReport
    {
        public ImportReport(IReadOnlyList<ImportRuleResult> results)
        {
            Results = results;
        }

        public IReadOnlyList<ImportRuleResult> Results { get; }
        public bool Passed => Results.All(r => r.Passed);
        public ImportRuleResult this[string rule] => Results.First(r => r.Rule == rule);

        public override string ToString()
        {
            var builder = new StringBuilder(Passed ? "Import validation passed" : "Import validation FAILED").AppendLine();
            foreach (var result in Results) builder.AppendLine(result.ToString());
            return builder.ToString();
        }
    }

    /// <summary>
    /// Import validation (03 §3.8, budgets 10 §10.1). A character enters the catalog only if every rule passes (I8).
    /// Machine-checked: SKELETON_HUMANOID, TRI_BUDGET, LOD_CHAIN, PBR_SEPARATE, SCALE_METRIC, BLINK_PRESENT,
    /// LICENCE_DECLARED, TEXTURE_BUDGET. Recorded human checks: POSE_VALIDATED (visual by definition) and NO_BAKED_LIGHT
    /// (not verifiable from pixels; pending owner decision).
    /// </summary>
    public static class BakedImportValidator
    {
        public const int TriangleBudget = 30000;
        public const int TextureBudget = 2048;
        public const int MinimumLods = 2;
        public const float FeetTolerance = 0.02f;
        public const float MinHeight = 0.5f;
        public const float MaxHeight = 2.5f;

        private static readonly string[] AlbedoProperties = { "_BaseMap", "_MainTex" };
        private const string NormalProperty = "_BumpMap";
        private const string MetallicProperty = "_MetallicGlossMap";

        public static ImportReport Validate(BakedCharacterDefinition definition, IReadOnlyList<string> availablePoses)
        {
            var results = new List<ImportRuleResult>();
            var prefab = definition != null ? definition.prefab : null;
            if (prefab == null)
            {
                results.Add(new ImportRuleResult("DEFINITION", false, "definition or prefab is missing"));
                return new ImportReport(results);
            }

            var animator = prefab.GetComponentInChildren<Animator>(true);
            results.Add(SkeletonHumanoid(animator));
            results.Add(TriangleBudgetRule(prefab, definition));
            results.Add(LodChain(prefab));
            results.Add(NoBakedLight(definition));
            results.Add(PbrSeparate(prefab, definition));
            results.Add(ScaleMetric(prefab, animator));
            results.Add(BlinkPresent(prefab, definition));
            results.Add(PoseValidated(definition, availablePoses ?? new string[0]));
            results.Add(LicenceDeclared(definition.licence));
            results.Add(TextureBudgetRule(prefab, definition));
            return new ImportReport(results);
        }

        [MenuItem("Holostudio/Baked/Validate Selected Character")]
        private static void ValidateSelection()
        {
            foreach (var definition in Selection.GetFiltered<BakedCharacterDefinition>(SelectionMode.Assets))
            {
                var report = Validate(definition, definition.validatedPoses);
                if (report.Passed) Debug.Log($"{definition.name}: {report}", definition);
                else Debug.LogError($"{definition.name}: {report}", definition);
            }
        }

        private static ImportRuleResult SkeletonHumanoid(Animator animator)
        {
            var ok = animator != null && animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman;
            return new ImportRuleResult("SKELETON_HUMANOID", ok, ok ? "Humanoid avatar is valid" : "no valid Humanoid avatar on the prefab");
        }

        private static ImportRuleResult TriangleBudgetRule(GameObject prefab, BakedCharacterDefinition definition)
        {
            var worst = TopLodTriangles(prefab);
            var worstName = "base mesh";
            foreach (var outfit in definition.outfits.Where(o => o != null && o.kind == BakedOutfitKind.Mesh && o.meshVariant != null))
            {
                var triangles = TopLodTriangles(outfit.meshVariant);
                if (triangles > worst)
                {
                    worst = triangles;
                    worstName = $"outfit '{outfit.outfitId}'";
                }
            }

            return new ImportRuleResult("TRI_BUDGET", worst <= TriangleBudget, $"{worst} triangles at top LOD ({worstName}); budget {TriangleBudget}");
        }

        private static int TopLodTriangles(GameObject root)
        {
            var lodGroup = root.GetComponentInChildren<LODGroup>(true);
            IEnumerable<Renderer> renderers = lodGroup != null && lodGroup.lodCount > 0
                ? lodGroup.GetLODs()[0].renderers.Where(r => r != null)
                : root.GetComponentsInChildren<Renderer>(true);
            return renderers.Sum(TriangleCount);
        }

        private static int TriangleCount(Renderer renderer)
        {
            var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                : renderer.GetComponent<MeshFilter>() is MeshFilter filter ? filter.sharedMesh : null;
            if (mesh == null) return 0;
            var total = 0;
            for (var i = 0; i < mesh.subMeshCount; i++) total += (int)(mesh.GetIndexCount(i) / 3);
            return total;
        }

        private static ImportRuleResult LodChain(GameObject prefab)
        {
            var lodGroup = prefab.GetComponentInChildren<LODGroup>(true);
            var count = lodGroup != null ? lodGroup.GetLODs().Count(l => l.renderers.Any(r => r != null)) : 0;
            return new ImportRuleResult("LOD_CHAIN", count >= MinimumLods, $"{count} LOD level(s) with renderers; required {MinimumLods}");
        }

        private static ImportRuleResult NoBakedLight(BakedCharacterDefinition definition)
        {
            var attestation = definition.albedoLightingChecked;
            return new ImportRuleResult("NO_BAKED_LIGHT", attestation.IsComplete,
                attestation.IsComplete
                    ? $"albedo lighting check recorded by {attestation.by} on {attestation.date}"
                    : "not machine-verifiable: record the albedo baked-light check (who, date) on the definition");
        }

        private static ImportRuleResult PbrSeparate(GameObject prefab, BakedCharacterDefinition definition)
        {
            foreach (var material in AllMaterials(prefab, definition))
            {
                if (Albedo(material) == null) return new ImportRuleResult("PBR_SEPARATE", false, $"material '{material.name}' has no albedo map");
                if (!material.HasProperty(NormalProperty) || material.GetTexture(NormalProperty) == null)
                    return new ImportRuleResult("PBR_SEPARATE", false, $"material '{material.name}' has no normal map");
                if (!material.HasProperty(MetallicProperty) || material.GetTexture(MetallicProperty) == null)
                    return new ImportRuleResult("PBR_SEPARATE", false, $"material '{material.name}' has no metallic/smoothness map");
            }

            return new ImportRuleResult("PBR_SEPARATE", true, "albedo, normal and metallic/smoothness maps present (URP packs smoothness in the metallic map)");
        }

        private static ImportRuleResult ScaleMetric(GameObject prefab, Animator animator)
        {
            if (!TryGeometryBounds(prefab, out var min, out var max)) return new ImportRuleResult("SCALE_METRIC", false, "no mesh geometry");
            var height = max.y - min.y;

            if (Mathf.Abs(min.y) > FeetTolerance)
                return new ImportRuleResult("SCALE_METRIC", false, $"feet at y={min.y:0.000} m; expected 0 ± {FeetTolerance}");
            if (height < MinHeight || height > MaxHeight)
                return new ImportRuleResult("SCALE_METRIC", false, $"height {height:0.00} m outside {MinHeight}–{MaxHeight} m: not in metres?");

            if (animator != null && animator.isHuman)
            {
                var left = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                var right = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                if (left != null && right != null)
                {
                    // Humanoid left is -X when facing +Z; a model facing -Z has its left leg at +X.
                    var across = prefab.transform.InverseTransformPoint(right.position) - prefab.transform.InverseTransformPoint(left.position);
                    if (across.x <= 0f) return new ImportRuleResult("SCALE_METRIC", false, "character does not face +Z");
                }
            }

            return new ImportRuleResult("SCALE_METRIC", true, $"height {height:0.00} m, feet at origin, facing +Z");
        }

        /// <summary>
        /// Bounds of the actual skinned geometry in the prefab root's space. Renderer.bounds is not used: for skinned
        /// meshes in the editor it is only refreshed on render, so it can describe a stale pose and pass a bad model.
        /// A persistent prefab asset is measured on a temporary instance.
        /// </summary>
        private static bool TryGeometryBounds(GameObject prefab, out Vector3 min, out Vector3 max)
        {
            min = Vector3.positiveInfinity;
            max = Vector3.negativeInfinity;
            var target = EditorUtility.IsPersistent(prefab) ? Object.Instantiate(prefab) : prefab;
            if (target != prefab) target.hideFlags = HideFlags.HideAndDontSave;
            var baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            var found = false;
            try
            {
                var root = target.transform;
                foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh;
                    if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                    {
                        skinned.BakeMesh(baked, true);
                        mesh = baked;
                    }
                    else if (renderer.GetComponent<MeshFilter>() is MeshFilter filter && filter.sharedMesh != null)
                    {
                        mesh = filter.sharedMesh;
                    }
                    else
                    {
                        continue;
                    }

                    foreach (var vertex in mesh.vertices)
                    {
                        var point = root.InverseTransformPoint(renderer.transform.TransformPoint(vertex));
                        min = Vector3.Min(min, point);
                        max = Vector3.Max(max, point);
                        found = true;
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(baked);
                if (target != prefab) Object.DestroyImmediate(target);
            }

            return found;
        }

        private static ImportRuleResult BlinkPresent(GameObject prefab, BakedCharacterDefinition definition)
        {
            var blink = definition.blink;
            if (!blink.authored || blink.eyeAlbedo == null) return new ImportRuleResult("BLINK_PRESENT", false, "blink region not authored");
            if (blink.closedOffset == Vector2.zero) return new ImportRuleResult("BLINK_PRESENT", false, "closed-eye offset is zero");
            if (!prefab.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Any(m => m != null && Albedo(m) == blink.eyeAlbedo))
                return new ImportRuleResult("BLINK_PRESENT", false, "eye albedo is not used by any material on the prefab");
            return new ImportRuleResult("BLINK_PRESENT", true, "blink region authored");
        }

        private static ImportRuleResult PoseValidated(BakedCharacterDefinition definition, IReadOnlyList<string> availablePoses)
        {
            var missing = availablePoses.Where(p => !definition.validatedPoses.Contains(p)).ToList();
            return new ImportRuleResult("POSE_VALIDATED", missing.Count == 0,
                missing.Count == 0 ? $"{availablePoses.Count} pose(s) visually validated" : "not validated: " + string.Join(", ", missing));
        }

        private static ImportRuleResult LicenceDeclared(LicenceDeclaration licence)
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(licence.source)) missing.Add("source");
            if (string.IsNullOrWhiteSpace(licence.plan)) missing.Add("plan");
            if (string.IsNullOrWhiteSpace(licence.date)) missing.Add("date");
            if (string.IsNullOrWhiteSpace(licence.rightsSummary)) missing.Add("rights summary");
            return new ImportRuleResult("LICENCE_DECLARED", missing.Count == 0,
                missing.Count == 0 ? "source, plan, date and rights recorded" : "missing: " + string.Join(", ", missing));
        }

        private static ImportRuleResult TextureBudgetRule(GameObject prefab, BakedCharacterDefinition definition)
        {
            var textures = AllMaterials(prefab, definition)
                .SelectMany(m => m.GetTexturePropertyNameIDs().Select(m.GetTexture))
                .Concat(definition.outfits.Where(o => o != null).SelectMany(o => o.textures).Where(t => t != null).Select(t => t.replacement))
                .Where(t => t != null)
                .Distinct();
            var oversized = textures.FirstOrDefault(t => t.width > TextureBudget || t.height > TextureBudget);
            return new ImportRuleResult("TEXTURE_BUDGET", oversized == null,
                oversized == null ? $"all textures ≤ {TextureBudget}" : $"'{oversized.name}' is {oversized.width}×{oversized.height}");
        }

        private static IEnumerable<Material> AllMaterials(GameObject prefab, BakedCharacterDefinition definition) =>
            prefab.GetComponentsInChildren<Renderer>(true)
                .Concat(definition.outfits.Where(o => o != null && o.meshVariant != null).SelectMany(o => o.meshVariant.GetComponentsInChildren<Renderer>(true)))
                .SelectMany(r => r.sharedMaterials)
                .Where(m => m != null)
                .Distinct();

        private static Texture Albedo(Material material)
        {
            foreach (var property in AlbedoProperties)
                if (material.HasProperty(property) && material.GetTexture(property) != null) return material.GetTexture(property);
            return null;
        }
    }
}
