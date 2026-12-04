using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Railway.Generators;

/// <summary>
/// ROP002: a Railway wrapper that holds one of Railway's own types as its value.
/// <list type="bullet">
/// <item>A <c>Result&lt;T&gt;</c> whose value is an Error, an Ok or a Result: in a <c>Result&lt;Error&gt;</c> an Error converts
/// as the value, onto the green track, which silently turns failures into successes.</item>
/// <item>An <c>Optional&lt;T&gt;</c> whose value is an Optional, a Set or an Unset: the inner "provided" and "not provided" mix
/// with the outer ones, so a PATCH can no longer say which one it means.</item>
/// </list>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ResultOfRailwayTypeAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ROP002";

    private const string ResultReason = "an Error assigned to it lands on the green track";

    private const string OptionalReason = "its own provided and not-provided states mix with those of the outer Optional";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "A Result or an Optional holds a Railway type as its value",
        messageFormat: "'{0}' holds a Railway type as its value; {1}",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "In a Result<Error>, Result<Ok<T>> or Result<Result<T>>, the implicit conversion from the value type wins over the union's own conversion, so an Error becomes a success. In an Optional<Optional<T>>, Optional<Set<T>> or Optional<Unset>, the inner states cannot be told apart from the outer ones. Use a domain type as the value.",
        helpLinkUri: "https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP002.md");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeGenericName, SyntaxKind.GenericName);
    }

    private static void AnalyzeGenericName(SyntaxNodeAnalysisContext context)
    {
        var name = (GenericNameSyntax)context.Node;
        if (name.Identifier.ValueText is not ("Result" or "Optional") || name.TypeArgumentList.Arguments.Count != 1)
            return;

        if (context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is not INamedTypeSymbol type)
            return;

        string? reason =
            RailwayTypes.IsGenericResult(type) && RailwayTypes.IsRailwayType(type.TypeArguments[0]) ? ResultReason
            : RailwayTypes.IsOptional(type) && RailwayTypes.IsOptionalCase(type.TypeArguments[0]) ? OptionalReason
            : null;
        if (reason is null)
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            name.GetLocation(),
            type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
            reason));
    }
}
