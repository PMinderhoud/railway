using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Railway.Generators;

namespace Railway.CodeFixes;

/// <summary>Fixes ROP003: writes <c>_ = </c> before the call, which marks its result as ignored on purpose.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(IgnoredResultCodeFix)), Shared]
public sealed class IgnoredResultCodeFix : CodeFixProvider
{
    private const string Title = "Ignore the result on purpose with '_ = '";

    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(IgnoredResultAnalyzer.DiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
            return;

        foreach (var diagnostic in context.Diagnostics)
        {
            // A statement, or the body of a void lambda or expression-bodied member.
            var expression = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) switch
            {
                ExpressionStatementSyntax statement => statement.Expression,
                ArrowExpressionClauseSyntax arrow => arrow.Expression,
                ExpressionSyntax body => body,
                _ => null,
            };

            // Where something is named _, as in `_ => Save()`, `_ = ` would assign to it instead of discarding.
            if (expression is null || !model.LookupSymbols(expression.SpanStart, name: "_").IsEmpty)
                continue;

            context.RegisterCodeFix(
                CodeAction.Create(
                    Title,
                    _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(expression, Discard(expression)))),
                    equivalenceKey: Title),
                diagnostic);
        }
    }

    private static ExpressionSyntax Discard(ExpressionSyntax expression) =>
        SyntaxFactory.AssignmentExpression(
                SyntaxKind.SimpleAssignmentExpression, SyntaxFactory.IdentifierName("_"), expression.WithoutLeadingTrivia())
            .WithLeadingTrivia(expression.GetLeadingTrivia());
}
