using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Railway.Generators;

/// <summary>
/// ROP002: a Railway wrapper that holds one of Railway's own types, or a type an Error converts to, as its value.
/// <list type="bullet">
/// <item>A <c>Result&lt;T&gt;</c> whose value is an Error, an Ok or a Result, or a type an Error converts to implicitly,
/// such as <c>object</c>, <c>dynamic</c> or <c>IEquatable&lt;Error&gt;</c>: an Error assigned to it converts as the value,
/// onto the green track, because the conversion from the value type wins over the union's own. That silently turns
/// failures into successes.</item>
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
        title: "A Result or an Optional holds a Railway type, or a type an Error converts to, as its value",
        messageFormat: "'{0}' holds {1} as its value; {2}",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "In a Result<Error>, Result<Ok<T>>, Result<Result<T>>, or a Result<T> whose T an Error converts to, such as Result<object>, the implicit conversion from the value type wins over the union's own conversion, so an Error becomes a success. In an Optional<Optional<T>>, Optional<Set<T>> or Optional<Unset>, the inner states cannot be told apart from the outer ones. Use a domain type as the value.",
        helpLinkUri: "https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP002.md");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var error = start.Compilation.GetTypeByMetadataName("Railway.Error");
            start.RegisterSyntaxNodeAction(node => AnalyzeGenericName(node, error), SyntaxKind.GenericName);
        });
    }

    private static void AnalyzeGenericName(SyntaxNodeAnalysisContext context, INamedTypeSymbol? error)
    {
        var name = (GenericNameSyntax)context.Node;
        if (name.Identifier.ValueText is not ("Result" or "Optional") || name.TypeArgumentList.Arguments.Count != 1)
            return;

        if (context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is not INamedTypeSymbol { TypeArguments.Length: 1 } type)
            return;

        var value = type.TypeArguments[0];
        (string What, string Reason)? problem =
            RailwayTypes.IsGenericResult(type) && RailwayTypes.IsRailwayType(value) ? ("a Railway type", ResultReason)
            : RailwayTypes.IsGenericResult(type) && ErrorConvertsTo(value, error, context.SemanticModel.Compilation) ? (value.ToDisplayString(), ResultReason)
            : RailwayTypes.IsOptional(type) && RailwayTypes.IsOptionalCase(value) ? ("a Railway type", OptionalReason)
            : null;
        if (problem is not { } found)
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            name.GetLocation(),
            type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
            found.What,
            found.Reason));
    }

    // object, dynamic, or an interface Error implements: Result's conversion from T then takes an Error as the value.
    // A type parameter is left alone: inside generic code the conversion is bound without knowing T.
    private static bool ErrorConvertsTo(ITypeSymbol value, INamedTypeSymbol? error, Compilation compilation) =>
        error is not null
        && value.TypeKind is not TypeKind.TypeParameter
        && compilation.ClassifyCommonConversion(error, value) is { Exists: true, IsImplicit: true, IsUserDefined: false };
}
