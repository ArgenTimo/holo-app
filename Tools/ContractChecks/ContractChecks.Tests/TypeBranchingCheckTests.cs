namespace ContractChecks.Tests;

// I1 and 02 §2.3: no branching on avatar type outside app.shell construction.
public sealed class TypeBranchingCheckTests : IDisposable
{
    private const string Contract = """
        namespace Holostudio.Avatar.Core { public interface IAvatarInstance { AvatarReference Reference { get; } } }
        """;

    private const string BakedImplementation = """
        using Holostudio.Avatar.Core;
        namespace Holostudio.Avatar.Baked
        {
            public class BakedAvatar : IAvatarInstance
            {
                public AvatarReference Reference => null;
                public override bool Equals(object other) => other is BakedAvatar;
            }
            public sealed class LodBakedAvatar : BakedAvatar { }
        }
        """;

    private readonly TestRepo _repo = new();

    public TypeBranchingCheckTests()
    {
        // Source rules are isolated from assembly rules by starting from a valid package layout.
        _repo.ValidSharedPackages()
            .File("Packages/com.holostudio.avatar.core/Runtime/IAvatarInstance.cs", Contract)
            .File("Packages/com.holostudio.avatar.baked/Runtime/BakedAvatar.cs", BakedImplementation);
    }

    public void Dispose() => _repo.Dispose();

    private IReadOnlyList<Violation> CheckConsumer(string body, string path = "Assets/App/Capture/Consumer.cs") =>
        _repo.File(path, $$"""
            using Holostudio.Avatar.Core;
            using Holostudio.Avatar.Baked;
            class Consumer
            {
                void Run(IAvatarInstance avatar, System.Collections.Generic.List<IAvatarInstance> all)
                {
                    {{body}}
                }
            }
            """).Check();

    [Theory]
    [InlineData("if (avatar is BakedAvatar) { }")]
    [InlineData("if (avatar is BakedAvatar baked) { }")]
    [InlineData("var baked = avatar as BakedAvatar;")]
    [InlineData("var baked = (BakedAvatar)avatar;")]
    [InlineData("var same = avatar.GetType() == typeof(BakedAvatar);")]
    [InlineData("switch (avatar) { case BakedAvatar: break; }")]
    [InlineData("var kind = avatar switch { BakedAvatar b => 1, _ => 0 };")]
    [InlineData("if (avatar is BakedAvatar { Reference: null }) { }")]
    [InlineData("var only = System.Linq.Enumerable.OfType<BakedAvatar>(all);")]
    [InlineData("if (avatar is Holostudio.Avatar.Baked.BakedAvatar) { }")]
    public void Type_branch_outside_shell_fails(string body)
    {
        ViolationAssert.Single(CheckConsumer(body), TypeBranchingCheck.TypeRule);
    }

    [Fact]
    public void Branch_on_indirect_implementation_fails()
    {
        ViolationAssert.Single(CheckConsumer("if (avatar is LodBakedAvatar) { }"), TypeBranchingCheck.TypeRule);
    }

    [Fact]
    public void Branch_on_interface_extending_the_contract_fails()
    {
        _repo.File("Packages/com.holostudio.avatar.baked/Runtime/IBakedAvatar.cs",
            "namespace Holostudio.Avatar.Baked { public interface IBakedAvatar : Holostudio.Avatar.Core.IAvatarInstance { } }");

        ViolationAssert.Single(CheckConsumer("if (avatar is IBakedAvatar) { }"), TypeBranchingCheck.TypeRule);
    }

    [Fact]
    public void Branch_hidden_in_conditional_compilation_fails()
    {
        var body = """
            #if UNITY_EDITOR
                    if (avatar is BakedAvatar) { }
            #endif
            """;

        ViolationAssert.Single(CheckConsumer(body), TypeBranchingCheck.TypeRule);
    }

    [Fact]
    public void Type_use_inside_shell_passes()
    {
        ViolationAssert.None(CheckConsumer("var baked = avatar as BakedAvatar;", "Assets/App/Shell/AvatarFactory.cs"));
    }

    [Fact]
    public void Type_test_inside_the_implementation_itself_passes()
    {
        // BakedAvatar.Equals uses `other is BakedAvatar`: a type testing itself is not a consumer branch.
        ViolationAssert.None(_repo.Check());
    }

    [Fact]
    public void Test_against_the_contract_interface_passes()
    {
        ViolationAssert.None(CheckConsumer("object o = avatar; if (o is IAvatarInstance) { }"));
    }

    [Fact]
    public void Comparing_avatar_source_outside_shell_fails()
    {
        ViolationAssert.Single(CheckConsumer("if (avatar.Reference.Source == default) { }"), TypeBranchingCheck.SourceRule);
    }

    [Fact]
    public void Switching_on_avatar_source_outside_shell_fails()
    {
        ViolationAssert.Single(CheckConsumer("switch (avatar.Reference.Source) { default: break; }"), TypeBranchingCheck.SourceRule);
    }

    [Fact]
    public void Naming_the_source_id_type_outside_allowed_paths_fails()
    {
        ViolationAssert.Single(CheckConsumer("AvatarSourceId id = default;"), TypeBranchingCheck.SourceRule);
    }

    [Fact]
    public void Reading_source_without_comparing_passes()
    {
        ViolationAssert.None(CheckConsumer("var source = avatar.Reference.Source;"));
    }
}
