namespace ContractChecks.Tests;

// I2 and 02 §2.3: shared assemblies reference only their allowed set; the check fails by name.
public sealed class AssemblyIsolationCheckTests : IDisposable
{
    private readonly TestRepo _repo = new();

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void Valid_layout_passes()
    {
        _repo.ValidSharedPackages();

        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void Empty_repository_passes_because_no_shared_package_exists_yet()
    {
        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void Core_referencing_any_assembly_fails_naming_both()
    {
        _repo.ValidSharedPackages()
            .Asmdef("Assets/App/Catalog", "Holostudio.App.Catalog")
            .Asmdef($"{TestRepo.CorePackage}/Runtime", "Holostudio.Avatar.Core", references: new[] { "Holostudio.App.Catalog" });

        var violation = ViolationAssert.Single(_repo.Check(), "ASM-ISOLATION");
        Assert.Contains("'Holostudio.Avatar.Core'", violation.Message);
        Assert.Contains("'Holostudio.App.Catalog'", violation.Message);
    }

    [Fact]
    public void Reference_by_guid_is_resolved_before_checking()
    {
        _repo.ValidSharedPackages()
            .Asmdef("Packages/com.holostudio.avatar.baked/Runtime", "Holostudio.Avatar.Baked",
                references: new[] { "Holostudio.Avatar.Core" }, guid: "0123456789abcdef0123456789abcdef")
            .Asmdef($"{TestRepo.PresentationPackage}/Runtime", "Holostudio.Avatar.Presentation",
                references: new[] { "Holostudio.Avatar.Core", "GUID:0123456789ABCDEF0123456789ABCDEF" });

        var violations = _repo.Check();

        Assert.Contains(violations, v => v.RuleId == "ASM-ISOLATION" && v.Message.Contains("'Holostudio.Avatar.Baked'"));
    }

    [Fact]
    public void Unresolvable_guid_reference_fails()
    {
        _repo.ValidSharedPackages()
            .Asmdef($"{TestRepo.CorePackage}/Serialization", "Holostudio.Avatar.Core.Serialization",
                references: new[] { "Holostudio.Avatar.Core", "GUID:ffffffffffffffffffffffffffffffff" });

        ViolationAssert.Single(_repo.Check(), "ASM-UNRESOLVED");
    }

    [Fact]
    public void Shared_assembly_without_override_references_fails()
    {
        // Without overrideReferences an auto-referenced DLL such as a JSON library leaks in silently.
        _repo.ValidSharedPackages()
            .Asmdef($"{TestRepo.CorePackage}/Runtime", "Holostudio.Avatar.Core", overrideReferences: false);

        ViolationAssert.Single(_repo.Check(), "ASM-OVERRIDE");
    }

    [Fact]
    public void Shared_assembly_with_precompiled_reference_fails()
    {
        _repo.ValidSharedPackages()
            .Asmdef($"{TestRepo.CorePackage}/Serialization", "Holostudio.Avatar.Core.Serialization",
                references: new[] { "Holostudio.Avatar.Core" }, precompiled: new[] { "Newtonsoft.Json.dll" });

        var violation = ViolationAssert.Single(_repo.Check(), "ASM-ISOLATION");
        Assert.Contains("Newtonsoft.Json.dll", violation.Message);
    }

    [Fact]
    public void Unlisted_assembly_inside_shared_package_fails()
    {
        _repo.ValidSharedPackages()
            .Asmdef($"{TestRepo.CorePackage}/Extras", "Holostudio.Avatar.Core.Extras");

        ViolationAssert.Single(_repo.Check(), "ASM-UNLISTED");
    }

    [Fact]
    public void Renamed_shared_assembly_fails_as_missing()
    {
        _repo.Package(TestRepo.CorePackage)
            .Asmdef($"{TestRepo.CorePackage}/Runtime", "Holostudio.Avatar.CoreRenamed")
            .Asmdef($"{TestRepo.CorePackage}/Serialization", "Holostudio.Avatar.Core.Serialization",
                references: new[] { "Holostudio.Avatar.CoreRenamed" });

        var violations = _repo.Check();

        Assert.Contains(violations, v => v.RuleId == "ASM-MISSING" && v.Message.Contains("'Holostudio.Avatar.Core'"));
    }

    [Fact]
    public void Test_assembly_referencing_outside_its_package_fails()
    {
        _repo.ValidSharedPackages()
            .Asmdef("Assets/App/Shell", "Holostudio.App.Shell")
            .Asmdef($"{TestRepo.CorePackage}/Tests/Editor", "Holostudio.Avatar.Core.Tests",
                references: new[] { "Holostudio.Avatar.Core", "Holostudio.App.Shell" },
                precompiled: new[] { "nunit.framework.dll" }, defines: new[] { "UNITY_INCLUDE_TESTS" });

        var violation = ViolationAssert.Single(_repo.Check(), "ASM-TEST");
        Assert.Contains("'Holostudio.App.Shell'", violation.Message);
    }

    [Fact]
    public void Presentation_test_assembly_may_reference_core_and_newtonsoft()
    {
        _repo.ValidSharedPackages()
            .Asmdef($"{TestRepo.PresentationPackage}/Tests/Editor", "Holostudio.Avatar.Presentation.Tests",
                references: new[] { "Holostudio.Avatar.Presentation", "Holostudio.Avatar.Core", "UnityEngine.TestRunner" },
                precompiled: new[] { "nunit.framework.dll", "Newtonsoft.Json.dll" },
                defines: new[] { "UNITY_INCLUDE_TESTS" });

        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void Runtime_assembly_may_not_use_newtonsoft_even_though_tests_may()
    {
        _repo.ValidSharedPackages()
            .Asmdef($"{TestRepo.CorePackage}/Serialization", "Holostudio.Avatar.Core.Serialization",
                references: new[] { "Holostudio.Avatar.Core" }, precompiled: new[] { "Newtonsoft.Json.dll" });

        ViolationAssert.Single(_repo.Check(), "ASM-ISOLATION");
    }

    [Fact]
    public void Test_assembly_without_test_define_constraint_fails()
    {
        _repo.ValidSharedPackages()
            .Asmdef($"{TestRepo.CorePackage}/Tests/Editor", "Holostudio.Avatar.Core.Tests",
                references: new[] { "Holostudio.Avatar.Core" }, precompiled: new[] { "nunit.framework.dll" });

        ViolationAssert.Single(_repo.Check(), "ASM-TEST");
    }

    [Fact]
    public void Shared_package_dependency_outside_allowed_set_fails()
    {
        _repo.ValidSharedPackages()
            .Package(TestRepo.CorePackage, "com.unity.nuget.newtonsoft-json");

        var violation = ViolationAssert.Single(_repo.Check(), "ASM-PKG-DEPENDENCY");
        Assert.Contains("com.unity.nuget.newtonsoft-json", violation.Message);
    }

    [Fact]
    public void Shared_package_without_manifest_fails()
    {
        _repo.ValidSharedPackages();
        File.Delete(Path.Combine(_repo.Root, TestRepo.PresentationPackage, "package.json"));

        ViolationAssert.Single(_repo.Check(), "ASM-PKG-MANIFEST");
    }

    [Fact]
    public void Baked_referencing_anything_but_core_fails()
    {
        _repo.ValidSharedPackages()
            .Asmdef("Packages/com.holostudio.avatar.baked/Runtime", "Holostudio.Avatar.Baked",
                references: new[] { "Holostudio.Avatar.Core", "Holostudio.Avatar.Presentation" });

        ViolationAssert.Single(_repo.Check(), "ASM-ISOLATION");
    }

    [Fact]
    public void Baked_referenced_by_app_module_other_than_shell_fails()
    {
        _repo.ValidSharedPackages()
            .Asmdef("Packages/com.holostudio.avatar.baked/Runtime", "Holostudio.Avatar.Baked",
                references: new[] { "Holostudio.Avatar.Core" })
            .Asmdef("Assets/App/Shell", "Holostudio.App.Shell", references: new[] { "Holostudio.Avatar.Baked" })
            .Asmdef("Assets/App/Capture", "Holostudio.App.Capture", references: new[] { "Holostudio.Avatar.Baked" });

        var violation = ViolationAssert.Single(_repo.Check(), "ASM-RESTRICTED");
        Assert.Contains("'Holostudio.App.Capture'", violation.Message);
    }

    [Fact]
    public void Malformed_asmdef_fails_instead_of_being_skipped()
    {
        _repo.ValidSharedPackages()
            .File($"{TestRepo.CorePackage}/Runtime/Broken.asmdef", "{ not json");

        ViolationAssert.Single(_repo.Check(), "ASM-MALFORMED");
    }
}
