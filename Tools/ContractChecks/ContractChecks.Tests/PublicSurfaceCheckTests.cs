namespace ContractChecks.Tests;

// 02 §2.1: the shared packages are a versioned contract from the first commit. Removals are forbidden and additions
// move the version, so neither may reach the editor project without someone deciding to record it.
public sealed class PublicSurfaceCheckTests : IDisposable
{
    private const string ContractSource = """
        namespace Holostudio.Avatar.Core
        {
            public interface IAvatarInstance
            {
                ApplyResult Apply(AvatarReference reference);
                bool TryGetFacet<T>(out T facet);
            }

            public sealed class AvatarReference
            {
                public AvatarReference(string id) { Id = id; }
                public string Id { get; }
                protected virtual int Version => 1;
            }

            public readonly struct ApplyResult
            {
                public bool Applied { get; }
            }

            internal sealed class HiddenDetail
            {
                public int NotPartOfTheContract { get; set; }
            }
        }
        """;

    private readonly TestRepo _repo = new();

    public PublicSurfaceCheckTests()
    {
        _repo.ValidSharedPackages().File($"{TestRepo.CorePackage}/Runtime/Contract.cs", ContractSource);
    }

    public void Dispose() => _repo.Dispose();

    private void Record() => PublicSurfaceCheck.Write(_repo.LoadWorkspace(), _repo.Config());

    private string BaselineDirectory() => Path.Combine(_repo.Root, _repo.Config().PublicSurface.BaselineDirectory);

    private IReadOnlyList<Violation> WithContract(string source) =>
        _repo.File($"{TestRepo.CorePackage}/Runtime/Contract.cs", source).Check();

    [Fact]
    public void Without_a_recorded_baseline_the_check_is_inactive()
    {
        // A partial checkout is quiet rather than wrong: nothing to compare against is not a violation.
        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void A_surface_that_has_not_changed_passes()
    {
        Record();

        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void Removing_a_public_member_fails()
    {
        Record();

        var violation = ViolationAssert.Single(
            WithContract(ContractSource.Replace("        bool TryGetFacet<T>(out T facet);\n", string.Empty)),
            PublicSurfaceCheck.RemovedRule);

        Assert.Contains("TryGetFacet", violation.Message);
    }

    [Fact]
    public void Narrowing_a_public_type_to_internal_fails_as_a_removal()
    {
        Record();

        var violations = WithContract(ContractSource.Replace("public readonly struct ApplyResult", "internal readonly struct ApplyResult"));

        Assert.Contains(violations, v => v.RuleId == PublicSurfaceCheck.RemovedRule && v.Message.Contains("ApplyResult"));
    }

    [Fact]
    public void Changing_a_signature_fails_as_a_removal_and_an_addition()
    {
        Record();

        var violations = WithContract(ContractSource.Replace("ApplyResult Apply(AvatarReference reference);",
            "ApplyResult Apply(AvatarReference reference, bool force);"));

        Assert.Contains(violations, v => v.RuleId == PublicSurfaceCheck.RemovedRule && v.Message.Contains("Apply"));
        Assert.Contains(violations, v => v.RuleId == PublicSurfaceCheck.AddedRule && v.Message.Contains("Apply"));
    }

    [Fact]
    public void Adding_a_public_member_fails_until_it_is_recorded()
    {
        Record();

        var extended = ContractSource.Replace("    public readonly struct ApplyResult\n    {",
            "    public readonly struct ApplyResult\n    {\n        public string Reason { get; }\n");
        var violation = ViolationAssert.Single(WithContract(extended), PublicSurfaceCheck.AddedRule);

        Assert.Contains("Reason", violation.Message);

        // Recording it deliberately is how an addition passes — the same gesture that should move the CHANGELOG.
        Record();
        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void Rewriting_a_property_in_expression_form_is_not_a_contract_change()
    {
        // `public string Id { get; }` and `public string Id => "…";` are the same contract. Reporting them as
        // different would fail on a refactor that changed nothing, which is how a gate earns the habit of being ignored.
        Record();

        ViolationAssert.None(WithContract(ContractSource.Replace("public string Id { get; }", "public string Id => \"id\";")));
    }

    [Fact]
    public void Changing_something_internal_is_not_a_contract_change()
    {
        Record();

        ViolationAssert.None(WithContract(ContractSource.Replace("public int NotPartOfTheContract { get; set; }",
            "public string NotPartOfTheContract { get; set; }")));
    }

    [Fact]
    public void A_shared_assembly_with_a_surface_and_no_baseline_fails()
    {
        Directory.CreateDirectory(BaselineDirectory());

        var violation = ViolationAssert.Single(_repo.Check(), PublicSurfaceCheck.MissingRule);

        Assert.Contains("Holostudio.Avatar.Core", violation.Message);
    }

    [Fact]
    public void Every_configured_assembly_has_a_committed_baseline_in_this_repository()
    {
        // The check above is inactive without a baseline, so this is what keeps the real baselines committed.
        var config = ChecksConfig.Load(Path.Combine(TestRepo.RepoRoot, "Tools", "ContractChecks", "rules.json"));
        Assert.NotEmpty(config.PublicSurface.Assemblies);

        foreach (var assembly in config.PublicSurface.Assemblies)
        {
            var path = Path.Combine(TestRepo.RepoRoot, config.PublicSurface.BaselineDirectory, assembly + ".txt");
            Assert.True(File.Exists(path), $"'{assembly}' has no committed public-surface baseline at {path}");
        }
    }
}
