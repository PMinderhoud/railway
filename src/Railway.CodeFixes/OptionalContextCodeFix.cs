using System;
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
using Microsoft.CodeAnalysis.Simplification;
using Railway.Generators;

namespace Railway.CodeFixes;

/// <summary>Fixes ROP005: adds <c>[JsonSerializable(typeof(X))]</c> below the attribute that leads to the <c>Optional&lt;X&gt;</c>.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OptionalContextCodeFix)), Shared]
public sealed class OptionalContextCodeFix : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(OptionalContextAnalyzer.DiagnosticId);

    // Not the batch fixer: one attribute can lack several types, and it drops edits that insert at the same position.
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(async (context, document, diagnostics) =>
            await AddAttributesAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (ValueType(diagnostic) is not { } valueType)
                continue;

            var title = $"Add [JsonSerializable(typeof({valueType.Replace("global::", "")}))]";
            context.RegisterCodeFix(
                CodeAction.Create(
                    title,
                    cancellationToken => AddAttributesAsync(context.Document, ImmutableArray.Create(diagnostic), cancellationToken),
                    equivalenceKey: title),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> AddAttributesAsync(
        Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
            return document;

        var missing = diagnostics
            .Select(d => (
                Attribute: root.FindNode(d.Location.SourceSpan).FirstAncestorOrSelf<AttributeSyntax>(),
                ValueType: ValueType(d)))
            .Where(m => m.Attribute?.Parent is AttributeListSyntax && m.ValueType is not null)
            .OrderBy(m => m.ValueType, StringComparer.Ordinal)
            .GroupBy(m => (AttributeListSyntax)m.Attribute!.Parent!)
            .ToList();

        var newRoot = root.TrackNodes(missing.Select(m => m.Key));
        foreach (var group in missing)
        {
            var added = group.Select(m => NewList(group.Key, m.Attribute!.Name, m.ValueType!));
            newRoot = newRoot.InsertNodesAfter(newRoot.GetCurrentNode(group.Key)!, added);
        }

        return document.WithSyntaxRoot(newRoot);
    }

    /// <summary>A list with one attribute, named and laid out like the existing one, but without its comments.</summary>
    private static AttributeListSyntax NewList(AttributeListSyntax existing, NameSyntax attributeName, string valueType)
    {
        var argument = SyntaxFactory.AttributeArgument(SyntaxFactory.TypeOfExpression(
            SyntaxFactory.ParseTypeName(valueType).WithAdditionalAnnotations(Simplifier.Annotation)));
        var list = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(
            SyntaxFactory.Attribute(
                attributeName.WithoutTrivia(),
                SyntaxFactory.AttributeArgumentList(SyntaxFactory.SingletonSeparatedList(argument)))));

        var lineEnd = existing.GetTrailingTrivia().LastOrDefault();
        if (!lineEnd.IsKind(SyntaxKind.EndOfLineTrivia))
            return list.WithTrailingTrivia(SyntaxFactory.Space);   // the class follows on the same line

        var indentation = existing.GetLeadingTrivia().LastOrDefault();
        return list
            .WithLeadingTrivia(indentation.IsKind(SyntaxKind.WhitespaceTrivia) ? SyntaxFactory.TriviaList(indentation) : default)
            .WithTrailingTrivia(lineEnd);
    }

    private static string? ValueType(Diagnostic diagnostic) =>
        diagnostic.Properties.TryGetValue(OptionalContextAnalyzer.ValueTypeProperty, out var valueType) ? valueType : null;
}
