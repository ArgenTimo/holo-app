using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContractChecks;

/// <summary>
/// Invariant I10 and 03 §3.2.1: capabilities are queried with Has, never matched. Flags capability
/// constants used in switch labels, patterns, when clauses and equality; capability identifiers written
/// as string literals outside their declaration; capability enums; and reflection over the capability list.
/// </summary>
public static class CapabilityMatchingCheck
{
    public const string MatchRule = "CAP-MATCH";
    public const string LiteralRule = "CAP-LITERAL";
    public const string EnumRule = "CAP-ENUM";
    public const string ReflectionRule = "CAP-REFLECT";

    public static IEnumerable<Violation> Run(Workspace workspace, ChecksConfig config)
    {
        var rule = config.CapabilityMatching;
        var (ids, declaringFiles) = CollectCapabilityIds(workspace.Sources, rule.CapabilitiesClass);
        var violations = new List<Violation>();

        foreach (var file in workspace.Sources)
        {
            var checkLiterals = ids.Count > 0
                                && !declaringFiles.Contains(file.RelativePath)
                                && !PathRules.IsUnderAny(file.RelativePath, rule.LiteralAllowedPaths);
            var checkReflection = !PathRules.IsUnderAny(file.RelativePath, rule.ReflectionAllowedPaths);

            foreach (var tree in file.Variants)
            {
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    switch (node)
                    {
                        // The registry's own kind enum (behavioral/descriptive/reserved) lives in core and is not a
                        // capability list; everywhere else an enum named after capabilities is one.
                        case EnumDeclarationSyntax e
                            when e.Identifier.ValueText.Contains("Capabilit", StringComparison.OrdinalIgnoreCase)
                                 && !PathRules.IsUnderAny(file.RelativePath, rule.EnumAllowedPaths):
                            violations.Add(SyntaxRules.ToViolation(EnumRule, file.RelativePath, e,
                                $"enum '{e.Identifier.ValueText}' models capabilities; capabilities are Capability values, never an enum (03 §3.2.2)"));
                            break;

                        case LiteralExpressionSyntax literal
                            when checkLiterals && literal.IsKind(SyntaxKind.StringLiteralExpression)
                                 && ids.Contains(literal.Token.ValueText)
                                 && !IsGovernedByArgument(literal, rule.GovernedByAttribute):
                            violations.Add(SyntaxRules.ToViolation(LiteralRule, file.RelativePath, literal,
                                $"capability identifier \"{literal.Token.ValueText}\" written as a literal; use {rule.CapabilitiesClass}.<Name> with {rule.QueryMethodName}() (I10)"));
                            break;

                        case MemberAccessExpressionSyntax access
                            when SyntaxRules.SimpleName(access.Expression) == rule.CapabilitiesClass
                                 && !rule.NonMatchingMembers.Contains(access.Name.Identifier.ValueText)
                                 && !IsQueryArgument(access, rule.QueryMethodName)
                                 && IsMatchingContext(access):
                            violations.Add(SyntaxRules.ToViolation(MatchRule, file.RelativePath, access,
                                $"matches on '{access}'; capabilities are queried with {rule.QueryMethodName}(), never matched (I10, 03 §3.2.1)"));
                            break;

                        case TypeOfExpressionSyntax typeOf
                            when checkReflection && SyntaxRules.SimpleName(typeOf.Type) == rule.CapabilitiesClass:
                            violations.Add(SyntaxRules.ToViolation(ReflectionRule, file.RelativePath, typeOf,
                                $"reflects over '{rule.CapabilitiesClass}'; the capability list is deliberately not enumerable (03 §3.2.2)"));
                            break;
                    }
                }
            }
        }

        return violations;
    }

    private static (HashSet<string> Ids, HashSet<string> DeclaringFiles) CollectCapabilityIds(
        IEnumerable<SourceFile> sources, string capabilitiesClass)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var files = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in sources)
        {
            foreach (var declaration in file.Variants[0].GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
                         .Where(c => c.Identifier.ValueText == capabilitiesClass))
            {
                files.Add(file.RelativePath);
                foreach (var literal in declaration.DescendantNodes().OfType<LiteralExpressionSyntax>()
                             .Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)))
                    ids.Add(literal.Token.ValueText);
            }
        }

        return (ids, files);
    }

    private static bool IsGovernedByArgument(SyntaxNode node, string attributeName)
    {
        var attribute = node.Ancestors().OfType<AttributeSyntax>().FirstOrDefault();
        if (attribute == null) return false;
        var name = SyntaxRules.SimpleName(attribute.Name);
        return name == attributeName || name == attributeName + "Attribute";
    }

    private static bool IsQueryArgument(ExpressionSyntax expression, string queryMethod) =>
        expression.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } }
        && SyntaxRules.SimpleName(invocation.Expression) == queryMethod;

    private static bool IsMatchingContext(ExpressionSyntax expression)
    {
        if (SyntaxRules.IsComparisonOperand(expression)) return true;

        foreach (var ancestor in expression.Ancestors())
        {
            switch (ancestor)
            {
                case SwitchLabelSyntax:
                case PatternSyntax:
                case WhenClauseSyntax:
                    return true;
                case StatementSyntax:
                case SwitchExpressionArmSyntax:
                case LambdaExpressionSyntax:
                case MemberDeclarationSyntax:
                    return false;
            }
        }

        return false;
    }
}
