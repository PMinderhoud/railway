using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Railway.Generators;

namespace Railway.CodeFixes;

/// <summary>
/// Fixes ROP006: turns <c>Check(x =&gt; cond ? error : Result.Success)</c> into <c>Ensure(x =&gt; !cond, error)</c>, and the
/// same for Bind and the async forms.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RuleAsStepCodeFix)), Shared]
public sealed class RuleAsStepCodeFix : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(RuleAsStepAnalyzer.DiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(RuleAsStepAnalyzer.MethodProperty, out var method) || method is null
                || diagnostic.AdditionalLocations.Count != 2)
            {
                continue;
            }

            var title = $"Use {method}";
            context.RegisterCodeFix(
                CodeAction.Create(title, cancellationToken => FixAsync(context.Document, diagnostic, method, cancellationToken), equivalenceKey: title),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> FixAsync(Document document, Diagnostic diagnostic, string method, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null
            || root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not LambdaExpressionSyntax lambda
            || lambda.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } arguments } argument
            || call.Expression is not MemberAccessExpressionSyntax access
            || root.FindNode(diagnostic.AdditionalLocations[0].SourceSpan) is not ExpressionSyntax condition
            || root.FindNode(diagnostic.AdditionalLocations[1].SourceSpan) is not ExpressionSyntax error)
        {
            return document;
        }

        var negate = diagnostic.Properties.TryGetValue(RuleAsStepAnalyzer.NegateProperty, out var n) && n == "true";
        var errorFunction = diagnostic.Properties.TryGetValue(RuleAsStepAnalyzer.ErrorFunctionProperty, out var f) && f == "true";

        var rule = WithBody(lambda, negate ? Negate(condition, model, cancellationToken) : Unparenthesized(condition.WithoutTrivia()));
        var errorArgument = errorFunction
            ? (ExpressionSyntax)WithBody(lambda.WithModifiers(SyntaxFactory.TokenList(lambda.Modifiers.Where(m => !m.IsKind(SyntaxKind.AsyncKeyword))))
                .WithoutLeadingTrivia(), error.WithoutTrivia())
            : error.WithoutTrivia();

        // A lambda over several lines gets its error on a line of its own, one level deeper than the line of the call.
        var separator = SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space);
        var lineEnd = lambda.DescendantTokens().SelectMany(t => t.TrailingTrivia).FirstOrDefault(t => t.IsKind(SyntaxKind.EndOfLineTrivia));
        if (lineEnd != default)
        {
            var indentation = Indentation(access.Name.Identifier);
            var unit = indentation.Contains("\t") ? "\t" : "    ";
            separator = separator.WithTrailingTrivia(lineEnd);
            errorArgument = errorArgument.WithLeadingTrivia(SyntaxFactory.Whitespace(indentation + unit));
        }

        var newArguments = arguments.WithArguments(SyntaxFactory.SeparatedList(
            [argument.WithNameColon(null).WithExpression(rule), SyntaxFactory.Argument(errorArgument)],
            [separator]));
        var newCall = call
            .WithExpression(access.WithName(SyntaxFactory.IdentifierName(method).WithTriviaFrom(access.Name)))
            .WithArgumentList(newArguments);
        return document.WithSyntaxRoot(root.ReplaceNode(call, newCall));
    }

    /// <summary>The whitespace before the first token on the token's line.</summary>
    private static string Indentation(SyntaxToken token)
    {
        for (var previous = token.GetPreviousToken(); previous != default && !previous.TrailingTrivia.Any(SyntaxKind.EndOfLineTrivia); previous = token.GetPreviousToken())
            token = previous;
        return string.Concat(token.LeadingTrivia.Reverse().TakeWhile(t => t.IsKind(SyntaxKind.WhitespaceTrivia)).Reverse());
    }

    /// <summary>
    /// The lambda with a new body, and without a return type such as <c>Result&lt;Pet&gt; (pet) =&gt; …</c>, which no longer
    /// fits. The parentheses the return type needed go as well when one untyped parameter is left: <c>pet =&gt; …</c>.
    /// </summary>
    private static LambdaExpressionSyntax WithBody(LambdaExpressionSyntax lambda, ExpressionSyntax body)
    {
        if (lambda is ParenthesizedLambdaExpressionSyntax { ReturnType: not null } typed)
        {
            lambda = typed.ParameterList.Parameters is { Count: 1 } parameters
                && parameters[0] is { Type: null, Default: null, Modifiers.Count: 0, AttributeLists.Count: 0 } parameter
                ? SyntaxFactory.SimpleLambdaExpression(parameter.WithoutTrivia().WithTrailingTrivia(SyntaxFactory.Space), body)
                    .WithModifiers(typed.Modifiers)
                    .WithAttributeLists(typed.AttributeLists)
                : typed.WithReturnType(null);
            lambda = lambda.WithLeadingTrivia(typed.GetLeadingTrivia());
        }

        return lambda.WithBlock(null).WithExpressionBody(body)
            .WithArrowToken(lambda.ArrowToken.WithTrailingTrivia(SyntaxFactory.Space));
    }

    /// <summary>The opposite of the condition, as simple as it stays equal: <c>!a</c> for <c>a</c>, <c>a != b</c> for <c>a == b</c>.</summary>
    private static ExpressionSyntax Negate(ExpressionSyntax condition, SemanticModel model, CancellationToken cancellationToken)
    {
        // Still the node in the tree, so the model can tell its types.
        condition = Unparenthesized(condition);
        switch (condition)
        {
            case PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not:
                return Unparenthesized(not.Operand).WithoutTrivia();
            case LiteralExpressionSyntax { RawKind: (int)SyntaxKind.TrueLiteralExpression }:
                return SyntaxFactory.LiteralExpression(SyntaxKind.FalseLiteralExpression);
            case LiteralExpressionSyntax { RawKind: (int)SyntaxKind.FalseLiteralExpression }:
                return SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression);
            case BinaryExpressionSyntax binary when Opposite(binary, model, cancellationToken) is var (kind, token):
                return SyntaxFactory.BinaryExpression(kind, binary.Left, SyntaxFactory.Token(token).WithTriviaFrom(binary.OperatorToken), binary.Right);
            case IsPatternExpressionSyntax { Pattern: UnaryPatternSyntax { RawKind: (int)SyntaxKind.NotPattern } not } isNot:
                return isNot.WithPattern(not.Pattern).WithoutTrivia();
            case IsPatternExpressionSyntax isPattern:
                return isPattern.WithoutTrivia().WithPattern(SyntaxFactory.UnaryPattern(SyntaxFactory.Token(SyntaxKind.NotKeyword).WithTrailingTrivia(SyntaxFactory.Space), isPattern.Pattern));
            case IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax
                or AwaitExpressionSyntax or ConditionalAccessExpressionSyntax or PrefixUnaryExpressionSyntax:
                return SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, condition.WithoutTrivia());
            default:
                return SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, SyntaxFactory.ParenthesizedExpression(condition.WithoutTrivia()));
        }
    }

    /// <summary>
    /// The opposite comparison. An order comparison only on built-in types without NaN, and not lifted to nullable:
    /// <c>!(a &lt; b)</c> is not <c>a &gt;= b</c> when a is NaN or null.
    /// </summary>
    private static (SyntaxKind Kind, SyntaxKind Token)? Opposite(BinaryExpressionSyntax binary, SemanticModel model, CancellationToken cancellationToken)
    {
        switch (binary.Kind())
        {
            case SyntaxKind.EqualsExpression:
                return (SyntaxKind.NotEqualsExpression, SyntaxKind.ExclamationEqualsToken);
            case SyntaxKind.NotEqualsExpression:
                return (SyntaxKind.EqualsExpression, SyntaxKind.EqualsEqualsToken);
        }

        if (model.GetOperation(binary, cancellationToken) is not IBinaryOperation { IsLifted: false, OperatorMethod: null } operation
            || operation.LeftOperand.Type is not { } type
            || type.SpecialType is SpecialType.System_Single or SpecialType.System_Double
            || (type.SpecialType == SpecialType.None && type.TypeKind != TypeKind.Enum))
        {
            return null;
        }

        return binary.Kind() switch
        {
            SyntaxKind.LessThanExpression => (SyntaxKind.GreaterThanOrEqualExpression, SyntaxKind.GreaterThanEqualsToken),
            SyntaxKind.LessThanOrEqualExpression => (SyntaxKind.GreaterThanExpression, SyntaxKind.GreaterThanToken),
            SyntaxKind.GreaterThanExpression => (SyntaxKind.LessThanOrEqualExpression, SyntaxKind.LessThanEqualsToken),
            SyntaxKind.GreaterThanOrEqualExpression => (SyntaxKind.LessThanExpression, SyntaxKind.LessThanToken),
            _ => null,
        };
    }

    private static ExpressionSyntax Unparenthesized(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
            expression = parenthesized.Expression;
        return expression;
    }
}
