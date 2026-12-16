using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>One measured member: <c>Key</c> is <c>relative/path.cs|Type.Member(paramcount)</c>.</summary>
internal sealed record MemberComplexity(string Key, int Value);

/// <summary>
/// McCabe cyclomatic complexity per member, from syntax only (E1, I132).
/// Value = 1 + if (each else-if is its own if) + non-default case labels + for/foreach/while/do + catch
/// + ?: + ?? + ??= + &amp;&amp; + || + pattern and/or + non-discard switch-expression arms + when clauses / catch filters.
/// Lambdas count toward their containing member. A local function is its own member and does not count toward its parent.
/// </summary>
internal static class CyclomaticComplexity
{
    public static IReadOnlyList<MemberComplexity> Measure(string relativePath, string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var results = new List<MemberComplexity>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var node in root.DescendantNodes())
        {
            var name = MemberName(node);
            if (name is null)
                continue;

            var key = $"{relativePath}|{name}";
            seen[key] = seen.TryGetValue(key, out var count) ? count + 1 : 1;
            if (seen[key] > 1)
                key += "#" + seen[key];

            results.Add(new MemberComplexity(key, 1 + CountDecisions(node)));
        }

        return results;
    }

    private static int CountDecisions(SyntaxNode member) =>
        member.DescendantNodes(descendIntoChildren: child => child == member || !IsSeparateMember(child))
            .Count(IsDecision);

    /// <summary>Nodes measured on their own, so their body does not count toward an enclosing member.</summary>
    private static bool IsSeparateMember(SyntaxNode node) =>
        node is LocalFunctionStatementSyntax or AccessorDeclarationSyntax or BaseMethodDeclarationSyntax or BaseTypeDeclarationSyntax;

    private static bool IsDecision(SyntaxNode node) => node switch
    {
        IfStatementSyntax => true,
        CaseSwitchLabelSyntax or CasePatternSwitchLabelSyntax => true,
        ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax => true,
        CatchClauseSyntax => true,
        ConditionalExpressionSyntax => true,
        BinaryExpressionSyntax binary => binary.Kind() is SyntaxKind.CoalesceExpression or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression,
        AssignmentExpressionSyntax assignment => assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression),
        BinaryPatternSyntax => true,
        SwitchExpressionArmSyntax arm => arm.Pattern is not DiscardPatternSyntax,
        WhenClauseSyntax or CatchFilterClauseSyntax => true,
        _ => false,
    };

    /// <summary>The member name for measured nodes, or null for any other node.</summary>
    private static string? MemberName(SyntaxNode node)
    {
        switch (node)
        {
            case MethodDeclarationSyntax method:
                return $"{TypePath(node)}.{method.Identifier.ValueText}({method.ParameterList.Parameters.Count})";
            case ConstructorDeclarationSyntax ctor:
                var ctorName = ctor.Modifiers.Any(SyntaxKind.StaticKeyword) ? ".cctor" : ".ctor";
                return $"{TypePath(node)}.{ctorName}({ctor.ParameterList.Parameters.Count})";
            case DestructorDeclarationSyntax:
                return $"{TypePath(node)}.Finalize(0)";
            case OperatorDeclarationSyntax op:
                return $"{TypePath(node)}.operator{op.OperatorToken.Text}({op.ParameterList.Parameters.Count})";
            case ConversionOperatorDeclarationSyntax conversion:
                return $"{TypePath(node)}.{conversion.ImplicitOrExplicitKeyword.Text} operator {conversion.Type}({conversion.ParameterList.Parameters.Count})";
            case AccessorDeclarationSyntax accessor when accessor.Parent?.Parent is BasePropertyDeclarationSyntax owner:
                return $"{TypePath(node)}.{PropertyName(owner)}.{accessor.Keyword.Text}({ParameterCount(owner)})";
            case PropertyDeclarationSyntax { ExpressionBody: not null } property:
                return $"{TypePath(node)}.{property.Identifier.ValueText}.get(0)";
            case IndexerDeclarationSyntax { ExpressionBody: not null } indexer:
                return $"{TypePath(node)}.this[].get({indexer.ParameterList.Parameters.Count})";
            case LocalFunctionStatementSyntax local:
                var parent = node.Ancestors().Select(MemberName).FirstOrDefault(name => name is not null) ?? TypePath(node);
                return $"{parent}.{local.Identifier.ValueText}({local.ParameterList.Parameters.Count})";
            default:
                return null;
        }
    }

    private static string PropertyName(BasePropertyDeclarationSyntax owner) => owner switch
    {
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        EventDeclarationSyntax evt => evt.Identifier.ValueText,
        IndexerDeclarationSyntax => "this[]",
        _ => "?",
    };

    private static int ParameterCount(BasePropertyDeclarationSyntax owner) =>
        owner is IndexerDeclarationSyntax indexer ? indexer.ParameterList.Parameters.Count : 0;

    private static string TypePath(SyntaxNode node)
    {
        var names = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(type => type.Identifier.ValueText).Reverse().ToList();
        return names.Count == 0 ? "<global>" : string.Join('.', names);
    }
}
