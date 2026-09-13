namespace ContractChecks.Tests;

// I10 and 03 §3.2.1: capabilities are queried with Has, never matched.
public sealed class CapabilityMatchingCheckTests : IDisposable
{
    private const string CapabilitiesDeclaration = """
        namespace Holostudio.Avatar.Core
        {
            public readonly struct Capability { internal Capability(string id) { Id = id; } public string Id { get; } }
            public interface ICapabilitySet { bool Has(Capability capability); }
            public static class Capabilities
            {
                public static readonly Capability PoseLibrary = new Capability("pose.library");
                public static readonly Capability GarmentBakedSets = new Capability("garment.baked_sets");
                public static bool TryParse(string id, out Capability capability) { capability = default; return false; }
            }
        }
        """;

    private readonly TestRepo _repo = new();

    public CapabilityMatchingCheckTests()
    {
        // Source rules are isolated from assembly rules by starting from a valid package layout.
        _repo.ValidSharedPackages()
            .File("Packages/com.holostudio.avatar.core/Runtime/Capabilities.cs", CapabilitiesDeclaration);
    }

    public void Dispose() => _repo.Dispose();

    private IReadOnlyList<Violation> CheckConsumer(string body, string path = "Assets/App/Shell/Consumer.cs") =>
        _repo.File(path, $$"""
            using Holostudio.Avatar.Core;
            class Consumer
            {
                [GovernedBy("pose.library")] interface IFacet { }
                void Run(ICapabilitySet set, Capability capability)
                {
                    {{body}}
                }
            }
            """).Check();

    [Theory]
    [InlineData("if (capability == Capabilities.PoseLibrary) { }")]
    [InlineData("if (Capabilities.PoseLibrary != capability) { }")]
    [InlineData("if (capability.Equals(Capabilities.PoseLibrary)) { }")]
    [InlineData("if (Capabilities.PoseLibrary.Equals(capability)) { }")]
    [InlineData("switch (capability) { case var c when c == Capabilities.PoseLibrary: break; }")]
    [InlineData("var x = capability switch { var c when c.Equals(Capabilities.GarmentBakedSets) => 1, _ => 0 };")]
    public void Matching_a_capability_constant_fails(string body)
    {
        Assert.Contains(CheckConsumer(body), v => v.RuleId == CapabilityMatchingCheck.MatchRule);
    }

    [Theory]
    [InlineData("switch (capability.Id) { case \"pose.library\": break; }")]
    [InlineData("if (capability.Id == \"garment.baked_sets\") { }")]
    public void Capability_identifier_literal_outside_its_declaration_fails(string body)
    {
        ViolationAssert.Single(CheckConsumer(body), CapabilityMatchingCheck.LiteralRule);
    }

    [Theory]
    [InlineData("if (set.Has(Capabilities.PoseLibrary)) { }")]
    [InlineData("var ok = set.Has(Capabilities.PoseLibrary) && !set.Has(Capabilities.GarmentBakedSets);")]
    [InlineData("switch (1) { case 1 when set.Has(Capabilities.PoseLibrary): break; }")]
    [InlineData("var declared = new[] { Capabilities.PoseLibrary, Capabilities.GarmentBakedSets };")]
    [InlineData("Capabilities.TryParse(\"x\", out var parsed);")]
    public void Querying_or_declaring_capabilities_passes(string body)
    {
        ViolationAssert.None(CheckConsumer(body));
    }

    [Fact]
    public void GovernedBy_attribute_argument_is_the_allowed_literal_site()
    {
        // The consumer template declares [GovernedBy("pose.library")]; nothing else uses a literal.
        ViolationAssert.None(CheckConsumer("var unused = 0;"));
    }

    [Fact]
    public void Literal_in_core_tests_passes()
    {
        ViolationAssert.None(CheckConsumer("Capabilities.TryParse(\"pose.library\", out var parsed);",
            "Packages/com.holostudio.avatar.core/Tests/Editor/CapabilitiesTests.cs"));
    }

    [Fact]
    public void Capability_enum_anywhere_fails()
    {
        _repo.File("Assets/App/Catalog/CapabilityKind.cs", "enum CapabilityKind { PoseLibrary, GarmentBakedSets }");

        ViolationAssert.Single(_repo.Check(), CapabilityMatchingCheck.EnumRule);
    }

    [Fact]
    public void Registry_kind_enum_in_core_runtime_passes()
    {
        _repo.File("Packages/com.holostudio.avatar.core/Runtime/CapabilityKind.cs",
            "enum CapabilityKind { Reserved, Descriptive, Behavioral }");

        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void Reflection_over_capabilities_outside_core_fails()
    {
        ViolationAssert.Single(CheckConsumer("var fields = typeof(Capabilities).GetFields();"), CapabilityMatchingCheck.ReflectionRule);
    }
}
