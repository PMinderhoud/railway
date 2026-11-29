using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Railway.Generators;

/// <summary>
/// ROP002: a <c>Result&lt;T&gt;</c> whose value type is itself an Error, an Ok or a Result.
/// In a <c>Result&lt;Error&gt;</c> an Error converts as the value, onto the green track, which
/// silently turns failures into successes.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ResultOfRailwayTypeAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ROP002";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "A Result holds an Error, an Ok or another Result as its value",
        messageFormat: "'{0}' holds a Railway type as its value; an Error assigned to it lands on the green track",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "In a Result<Error>, Result<Ok<T>> or Result<Result<T>>, the implicit conversion from the value type wins over the union's own conversion, so an Error becomes a success. Use Result<T> with a domain type, or Result for steps without a value.",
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
        if (name.Identifier.ValueText != "Result" || name.TypeArgumentList.Arguments.Count != 1)
            return;

        if (context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is not INamedTypeSymbol type
            || !RailwayTypes.IsGenericResult(type)
            || !RailwayTypes.IsRailwayType(type.TypeArguments[0]))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            name.GetLocation(),
            type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }
}
