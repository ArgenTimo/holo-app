using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContractChecks;

/// <summary>
/// Invariant I1: no consumer branches on avatar type outside shell construction. Flags type tests, casts,
/// typeof and type arguments naming any type that implements the avatar contract (directly or through
/// another type or interface), and comparisons on the avatar source identifier.
/// </summary>
public static class TypeBranchingCheck
{
    public const string TypeRule = "TYPE-BRANCH";
    public const string SourceRule = "SOURCE-BRANCH";

    public static IEnumerable<Violation> Run(Workspace workspace, ChecksConfig config)
    {
        var rule = config.TypeBranching;
        var implementations = CollectImplementations(workspace.Sources, rule.ContractInterface);
        var violations = new List<Violation>();

        foreach (var file in workspace.Sources)
        {
            var checkTypes = implementations.Count > 0 && !PathRules.IsUnderAny(file.RelativePath, rule.AllowedPaths);
            var checkSource = !PathRules.IsUnderAny(file.RelativePath, rule.SourceAllowedPaths);

            foreach (var tree in file.Variants)
            {
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    if (checkTypes) CheckTypeUse(file.RelativePath, node, implementations, violations);
                    if (checkSource) CheckSourceUse(file.RelativePath, node, rule, violations);
                }
            }
        }

        return violations;
    }

    private static HashSet<string> CollectImplementations(IEnumerable<SourceFile> sources, string contract)
    {
        var declarations = sources
            .SelectMany(s => s.Variants.Take(1))
            .SelectMany(t => t.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            .Where(d => d.BaseList != null)
            .ToList();

        var known = new HashSet<string>(StringComparer.Ordinal) { contract };
        bool added;
        do
        {
            added = false;
            foreach (var declaration in declarations)
            {
                var name = declaration.Identifier.ValueText;
                if (known.Contains(name)) continue;
                if (declaration.BaseList!.Types.Any(t => SyntaxRules.SimpleName(t.Type) is { } b && known.Contains(b)))
                {
                    known.Add(name);
                    added = true;
                }
            }
        } while (added);

        known.Remove(contract);
        return known;
    }

    private static void CheckTypeUse(string path, SyntaxNode node, HashSet<string> implementations,
        List<Violation> violations)
    {
        IEnumerable<SyntaxNode> named = node switch
        {
            BinaryExpressionSyntax b when b.IsKind(SyntaxKind.IsExpression) || b.IsKind(SyntaxKind.AsExpression)
                => new[] { b.Right },
            DeclarationPatternSyntax d => new[] { d.Type },
            TypePatternSyntax t => new[] { t.Type },
            RecursivePatternSyntax { Type: { } r } => new[] { r },
            ConstantPatternSyntax c => new[] { c.Expression },
            CaseSwitchLabelSyntax c => new[] { c.Value },
            CastExpressionSyntax c => new[] { c.Type },
            TypeOfExpressionSyntax t => new[] { t.Type },
            TypeArgumentListSyntax a => a.Arguments,
            _ => Array.Empty<SyntaxNode>(),
        };

        foreach (var target in named)
        {
            var name = SyntaxRules.SimpleName(target);
            if (name == null || !implementations.Contains(name)) continue;
            if (IsInsideOwnDeclaration(node, name)) continue;

            violations.Add(SyntaxRules.ToViolation(TypeRule, path, target,
                $"branches on avatar type '{name}'; query capabilities instead (I1, 02 §2.3)"));
        }
    }

    private static bool IsInsideOwnDeclaration(SyntaxNode node, string typeName) =>
        node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(d => d.Identifier.ValueText == typeName);

    private static void CheckSourceUse(string path, SyntaxNode node, TypeBranchingRule rule, List<Violation> violations)
    {
        if (!string.IsNullOrEmpty(rule.SourceIdType)
            && node is IdentifierNameSyntax identifier
            && identifier.Identifier.ValueText == rule.SourceIdType)
        {
            violations.Add(SyntaxRules.ToViolation(SourceRule, path, node,
                $"uses '{rule.SourceIdType}' outside shell construction; the avatar source is not a consumer concern (I1)"));
            return;
        }

        if (!string.IsNullOrEmpty(rule.SourceMemberName)
            && node is MemberAccessExpressionSyntax access
            && access.Name.Identifier.ValueText == rule.SourceMemberName
            && SyntaxRules.IsComparisonOperand(access))
        {
            violations.Add(SyntaxRules.ToViolation(SourceRule, path, node,
                $"compares '.{rule.SourceMemberName}' outside shell construction; branch on capabilities instead (I1)"));
        }
    }
}
