using System.Text.Json;

namespace ContractChecks;

/// <summary>Rules enforced by the checks. Loaded from rules.json; the rules are data, not code.</summary>
public sealed class ChecksConfig
{
    public List<string> ScanRoots { get; set; } = new();
    public List<SharedPackageRule> SharedPackages { get; set; } = new();
    public List<AssemblyRule> Assemblies { get; set; } = new();
    public List<RestrictedAssemblyRule> RestrictedAssemblies { get; set; } = new();
    public TestAssemblyRule TestAssemblies { get; set; } = new();
    public TypeBranchingRule TypeBranching { get; set; } = new();
    public CapabilityMatchingRule CapabilityMatching { get; set; } = new();
    public PublicSurfaceRule PublicSurface { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static ChecksConfig Load(string path)
    {
        using var stream = File.OpenRead(path);
        var config = JsonSerializer.Deserialize<ChecksConfig>(stream, Options)
                     ?? throw new InvalidDataException("config is empty");
        config.Validate();
        return config;
    }

    private void Validate()
    {
        if (ScanRoots.Count == 0)
            throw new InvalidDataException("scanRoots must not be empty");
        if (string.IsNullOrWhiteSpace(TypeBranching.ContractInterface))
            throw new InvalidDataException("typeBranching.contractInterface is required");
        if (string.IsNullOrWhiteSpace(CapabilityMatching.CapabilitiesClass))
            throw new InvalidDataException("capabilityMatching.capabilitiesClass is required");
        if (string.IsNullOrWhiteSpace(TestAssemblies.NameSuffix))
            throw new InvalidDataException("testAssemblies.nameSuffix is required");
    }
}

public sealed class SharedPackageRule
{
    public string Path { get; set; } = "";
    public List<string> AllowedPackageDependencies { get; set; } = new();
    public List<AssemblyRule> Assemblies { get; set; } = new();
}

public sealed class AssemblyRule
{
    public string Name { get; set; } = "";
    public List<string> AllowedReferences { get; set; } = new();
}

public sealed class RestrictedAssemblyRule
{
    public string Name { get; set; } = "";
    public List<string> MayBeReferencedBy { get; set; } = new();
}

public sealed class TestAssemblyRule
{
    public string NameSuffix { get; set; } = "";
    public string RequiredDefineConstraint { get; set; } = "";
    public List<string> AllowedFrameworkReferences { get; set; } = new();
    public List<string> AllowedPrecompiledReferences { get; set; } = new();
}

public sealed class TypeBranchingRule
{
    public string ContractInterface { get; set; } = "";
    public List<string> AllowedPaths { get; set; } = new();
    public string SourceIdType { get; set; } = "";
    public string SourceMemberName { get; set; } = "";
    public List<string> SourceAllowedPaths { get; set; } = new();
}

/// <summary>Where the recorded public surface of each shared assembly lives (02 §2.1: a versioned contract).</summary>
public sealed class PublicSurfaceRule
{
    public string BaselineDirectory { get; set; } = "";
    public List<string> Assemblies { get; set; } = new();
}

public sealed class CapabilityMatchingRule
{
    public string CapabilitiesClass { get; set; } = "";
    public List<string> NonMatchingMembers { get; set; } = new();
    public string QueryMethodName { get; set; } = "";
    public string GovernedByAttribute { get; set; } = "";
    public List<string> LiteralAllowedPaths { get; set; } = new();
    public List<string> EnumAllowedPaths { get; set; } = new();
    public List<string> ReflectionAllowedPaths { get; set; } = new();
}
