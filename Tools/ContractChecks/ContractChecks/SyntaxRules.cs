using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContractChecks;

internal static class SyntaxRules
{
    /// <summary>The unqualified name of a type or name expression: <c>A.B.C&lt;T&gt;?</c> → <c>C</c>.</summary>
    public static string? SimpleName(SyntaxNode? node) => node switch
    {
        IdentifierNameSyntax i => i.Identifier.ValueText,
        GenericNameSyntax g => g.Identifier.ValueText,
        QualifiedNameSyntax q => SimpleName(q.Right),
        AliasQualifiedNameSyntax a => SimpleName(a.Name),
        MemberAccessExpressionSyntax m => SimpleName(m.Name),
        NullableTypeSyntax n => SimpleName(n.ElementType),
        _ => null,
    };

    /// <summary>
    /// True if the expression is compared for identity: an operand of == or !=, the subject or argument of
    /// Equals, the governing expression of a switch, or the subject of an is-pattern.
    /// </summary>
    public static bool IsComparisonOperand(ExpressionSyntax expression)
    {
        SyntaxNode node = expression;
        while (node.Parent is ParenthesizedExpressionSyntax) node = node.Parent;

        switch (node.Parent)
        {
            case BinaryExpressionSyntax binary
                when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
            case SwitchStatementSyntax switchStatement when switchStatement.Expression == node:
            case SwitchExpressionSyntax switchExpression when switchExpression.GoverningExpression == node:
            case IsPatternExpressionSyntax isPattern when isPattern.Expression == node:
                return true;
            case MemberAccessExpressionSyntax access
                when access.Expression == node && access.Name.Identifier.ValueText == "Equals"
                     && access.Parent is InvocationExpressionSyntax:
                return true;
            case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } }
                when SimpleName(invocation.Expression) == "Equals":
                return true;
            default:
                return false;
        }
    }

    public static Violation ToViolation(string ruleId, string path, SyntaxNode node, string message)
    {
        var position = node.GetLocation().GetLineSpan().StartLinePosition;
        return new Violation(ruleId, path, position.Line + 1, position.Character + 1, message);
    }
}
