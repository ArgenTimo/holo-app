using System.Text.Json;

namespace ContractChecks;

/// <summary>
/// Invariant I2 and 02 §2.3: shared assemblies reference only their allowed set, and only the shell
/// references restricted assemblies. The compiler enforces references too, but an edited asmdef still
/// compiles — this check fails by name instead.
/// </summary>
public static class AssemblyIsolationCheck
{
    public static IEnumerable<Violation> Run(Workspace workspace, ChecksConfig config)
    {
        var violations = new List<Violation>();
        var byGuid = workspace.Asmdefs
            .Where(a => a.Guid != null)
            .GroupBy(a => a.Guid!)
            .ToDictionary(g => g.Key, g => g.First().Name);

        var resolved = new Dictionary<AsmdefFile, List<string>>();
        foreach (var asmdef in workspace.Asmdefs)
        {
            var names = new List<string>();
            foreach (var reference in asmdef.References)
            {
                var name = Resolve(reference, byGuid);
                if (name == null)
                    violations.Add(new Violation("ASM-UNRESOLVED", asmdef.RelativePath, 0, 0,
                        $"'{asmdef.Name}' has reference '{reference}' that matches no asmdef in the scan roots"));
                else
                    names.Add(name);
            }

            resolved[asmdef] = names;
        }

        foreach (var package in config.SharedPackages)
        {
            if (!Directory.Exists(Path.Combine(workspace.Root, package.Path))) continue;

            var inPackage = workspace.Asmdefs.Where(a => PathRules.IsUnder(a.RelativePath, package.Path)).ToList();
            var packageAssemblyNames = inPackage.Select(a => a.Name).ToHashSet(StringComparer.Ordinal);

            foreach (var rule in package.Assemblies.Where(r => !packageAssemblyNames.Contains(r.Name)))
                violations.Add(new Violation("ASM-MISSING", package.Path, 0, 0,
                    $"shared package declares assembly '{rule.Name}' but no asmdef with that name exists in it"));

            foreach (var asmdef in inPackage)
            {
                var rule = package.Assemblies.FirstOrDefault(r => r.Name == asmdef.Name);
                if (rule != null)
                    CheckListed(asmdef, resolved[asmdef], rule, violations);
                else if (IsTest(asmdef, config))
                    CheckTest(asmdef, resolved[asmdef], TestReachable(package, packageAssemblyNames), config.TestAssemblies, violations);
                else
                    violations.Add(new Violation("ASM-UNLISTED", asmdef.RelativePath, 0, 0,
                        $"assembly '{asmdef.Name}' in shared package '{package.Path}' is not listed in rules.json; " +
                        "every shared assembly must declare its allowed references"));
            }

            CheckPackageManifest(workspace.Root, package, violations);
        }

        foreach (var rule in config.Assemblies)
        {
            foreach (var asmdef in workspace.Asmdefs.Where(a => a.Name == rule.Name))
                CheckListed(asmdef, resolved[asmdef], rule, violations);
        }

        foreach (var restricted in config.RestrictedAssemblies)
        {
            foreach (var asmdef in workspace.Asmdefs)
            {
                if (!resolved[asmdef].Contains(restricted.Name)) continue;
                if (restricted.MayBeReferencedBy.Contains(asmdef.Name) || IsTest(asmdef, config)) continue;

                violations.Add(new Violation("ASM-RESTRICTED", asmdef.RelativePath, 0, 0,
                    $"'{asmdef.Name}' references '{restricted.Name}', which only " +
                    $"{string.Join(", ", restricted.MayBeReferencedBy.Select(n => $"'{n}'"))} may reference"));
            }
        }

        return violations;
    }

    private static string? Resolve(string reference, IReadOnlyDictionary<string, string> byGuid)
    {
        const string guidPrefix = "GUID:";
        if (!reference.StartsWith(guidPrefix, StringComparison.OrdinalIgnoreCase)) return reference;
        return byGuid.TryGetValue(reference[guidPrefix.Length..].ToLowerInvariant(), out var name) ? name : null;
    }

    /// <summary>A test assembly may reach its own package and whatever that package's assemblies may reference.</summary>
    private static HashSet<string> TestReachable(SharedPackageRule package, IEnumerable<string> packageAssemblies)
    {
        var reachable = new HashSet<string>(packageAssemblies, StringComparer.Ordinal);
        reachable.UnionWith(package.Assemblies.SelectMany(a => a.AllowedReferences));
        return reachable;
    }

    private static bool IsTest(AsmdefFile asmdef, ChecksConfig config) =>
        asmdef.Name.EndsWith(config.TestAssemblies.NameSuffix, StringComparison.Ordinal);

    private static void CheckListed(AsmdefFile asmdef, IReadOnlyList<string> references, AssemblyRule rule,
        List<Violation> violations)
    {
        // Without overrideReferences every auto-referenced precompiled DLL in the project (e.g. a JSON
        // library pulled in by another package) silently becomes a dependency.
        if (!asmdef.OverrideReferences)
            violations.Add(new Violation("ASM-OVERRIDE", asmdef.RelativePath, 0, 0,
                $"'{asmdef.Name}' must set \"overrideReferences\": true so auto-referenced precompiled " +
                "assemblies cannot become dependencies silently"));

        foreach (var precompiled in asmdef.PrecompiledReferences)
            violations.Add(new Violation("ASM-ISOLATION", asmdef.RelativePath, 0, 0,
                $"'{asmdef.Name}' references precompiled '{precompiled}', which is not allowed"));

        foreach (var reference in references.Where(r => !rule.AllowedReferences.Contains(r)))
            violations.Add(new Violation("ASM-ISOLATION", asmdef.RelativePath, 0, 0,
                $"'{asmdef.Name}' references '{reference}'; allowed: " +
                (rule.AllowedReferences.Count == 0 ? "none" : string.Join(", ", rule.AllowedReferences))));
    }

    private static void CheckTest(AsmdefFile asmdef, IReadOnlyList<string> references,
        IReadOnlySet<string> packageAssemblies, TestAssemblyRule rule, List<Violation> violations)
    {
        if (!string.IsNullOrEmpty(rule.RequiredDefineConstraint)
            && !asmdef.DefineConstraints.Contains(rule.RequiredDefineConstraint))
            violations.Add(new Violation("ASM-TEST", asmdef.RelativePath, 0, 0,
                $"test assembly '{asmdef.Name}' must have define constraint '{rule.RequiredDefineConstraint}'"));

        if (!asmdef.OverrideReferences)
            violations.Add(new Violation("ASM-OVERRIDE", asmdef.RelativePath, 0, 0,
                $"test assembly '{asmdef.Name}' must set \"overrideReferences\": true"));

        foreach (var precompiled in asmdef.PrecompiledReferences.Where(p => !rule.AllowedPrecompiledReferences.Contains(p)))
            violations.Add(new Violation("ASM-TEST", asmdef.RelativePath, 0, 0,
                $"test assembly '{asmdef.Name}' references precompiled '{precompiled}', which is not allowed"));

        foreach (var reference in references.Where(r =>
                     !packageAssemblies.Contains(r) && !rule.AllowedFrameworkReferences.Contains(r)))
            violations.Add(new Violation("ASM-TEST", asmdef.RelativePath, 0, 0,
                $"test assembly '{asmdef.Name}' references '{reference}', which neither its package nor the package's allowed references include"));
    }

    private static void CheckPackageManifest(string root, SharedPackageRule package, List<Violation> violations)
    {
        var manifestRelative = package.Path.TrimEnd('/') + "/package.json";
        var manifestPath = Path.Combine(root, manifestRelative);
        if (!File.Exists(manifestPath))
        {
            violations.Add(new Violation("ASM-PKG-MANIFEST", manifestRelative, 0, 0, "shared package has no package.json"));
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (!document.RootElement.TryGetProperty("dependencies", out var dependencies)
                || dependencies.ValueKind != JsonValueKind.Object)
                return;

            foreach (var dependency in dependencies.EnumerateObject()
                         .Where(d => !package.AllowedPackageDependencies.Contains(d.Name)))
                violations.Add(new Violation("ASM-PKG-DEPENDENCY", manifestRelative, 0, 0,
                    $"package depends on '{dependency.Name}'; allowed: " +
                    (package.AllowedPackageDependencies.Count == 0
                        ? "none"
                        : string.Join(", ", package.AllowedPackageDependencies))));
        }
        catch (JsonException e)
        {
            violations.Add(new Violation("ASM-PKG-MANIFEST", manifestRelative, 0, 0, $"package.json is not valid JSON: {e.Message}"));
        }
    }
}
