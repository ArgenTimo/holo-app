using System.Text.Json;

namespace ContractChecks.Tests;

/// <summary>
/// A throwaway repository on disk, one per test. Checks always run against the real rules.json shipped
/// in the repository, so the tests verify the enforced configuration, not a test double of it.
/// </summary>
internal sealed class TestRepo : IDisposable
{
    public const string CorePackage = "Packages/com.holostudio.avatar.core";
    public const string PresentationPackage = "Packages/com.holostudio.avatar.presentation";

    private static readonly Lazy<string> RulesPath = new(FindRules);

    public string Root { get; } =
        Directory.CreateTempSubdirectory("contract-checks-").FullName;

    public TestRepo File(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return this;
    }

    public TestRepo Asmdef(string directory, string name, string[]? references = null,
        bool overrideReferences = true, string[]? precompiled = null, string[]? defines = null, string? guid = null)
    {
        var json = JsonSerializer.Serialize(new
        {
            name,
            references = references ?? Array.Empty<string>(),
            overrideReferences,
            precompiledReferences = precompiled ?? Array.Empty<string>(),
            defineConstraints = defines ?? Array.Empty<string>(),
        });
        File($"{directory}/{name}.asmdef", json);
        if (guid != null)
            File($"{directory}/{name}.asmdef.meta", $"fileFormatVersion: 2\nguid: {guid}\n");
        return this;
    }

    public TestRepo Package(string directory, params string[] dependencies)
    {
        var deps = dependencies.ToDictionary(d => d, _ => "0.1.0");
        return File($"{directory}/package.json", JsonSerializer.Serialize(new { name = Path.GetFileName(directory), dependencies = deps }));
    }

    /// <summary>A shared-package layout that satisfies every assembly rule.</summary>
    public TestRepo ValidSharedPackages()
    {
        Package(CorePackage)
            .Asmdef($"{CorePackage}/Runtime", "Holostudio.Avatar.Core")
            .Asmdef($"{CorePackage}/Serialization", "Holostudio.Avatar.Core.Serialization",
                references: new[] { "Holostudio.Avatar.Core" })
            .Asmdef($"{CorePackage}/Tests/Editor", "Holostudio.Avatar.Core.Tests",
                references: new[] { "Holostudio.Avatar.Core", "Holostudio.Avatar.Core.Serialization", "UnityEngine.TestRunner", "UnityEditor.TestRunner" },
                precompiled: new[] { "nunit.framework.dll" },
                defines: new[] { "UNITY_INCLUDE_TESTS" });
        Package(PresentationPackage, "com.holostudio.avatar.core", "com.unity.render-pipelines.universal")
            .Asmdef($"{PresentationPackage}/Runtime", "Holostudio.Avatar.Presentation",
                references: new[] { "Holostudio.Avatar.Core", "Unity.RenderPipelines.Universal.Runtime" });
        return this;
    }

    /// <summary>The repository these tests run inside, found from the rules file the checks are configured by.</summary>
    public static string RepoRoot =>
        Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(RulesPath.Value)!)!)!;

    public ChecksConfig Config() => ChecksConfig.Load(RulesPath.Value);

    public Workspace LoadWorkspace() => Workspace.Load(Root, Config());

    public IReadOnlyList<Violation> Check() =>
        ContractCheckRunner.Run(Root, ChecksConfig.Load(RulesPath.Value));

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { /* best effort cleanup of a temp directory */ }
    }

    private static string FindRules()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Tools", "ContractChecks", "rules.json");
            if (System.IO.File.Exists(candidate)) return candidate;
        }

        throw new FileNotFoundException("Tools/ContractChecks/rules.json not found above the test binaries");
    }
}

internal static class ViolationAssert
{
    public static Violation Single(IReadOnlyList<Violation> violations, string ruleId)
    {
        var matching = violations.Where(v => v.RuleId == ruleId).ToList();
        Assert.True(matching.Count == 1,
            $"expected exactly one {ruleId}, got:\n{string.Join("\n", violations)}");
        return matching[0];
    }

    public static void None(IReadOnlyList<Violation> violations) =>
        Assert.True(violations.Count == 0, $"expected no violations, got:\n{string.Join("\n", violations)}");
}
