using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Railway.Generators;

/// <summary>
/// ROP001: the general <c>ToResult&lt;T&gt;(this T)</c> is called on a value that already is a
/// Railway result, an Ok or an Error. That wraps it a second time, for example into a
/// <c>Result&lt;Result&lt;T&gt;&gt;</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ToResultOnResultAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ROP001";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "ToResult is called on a value that already is a result",
        messageFormat: "ToResult wraps '{0}' into another Result; use the value directly",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Calling the general ToResult<T>(this T) on a Result, Ok or Error wraps it a second time. Return an Ok or Error directly, or use the value as it is.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;

        if (method.Name != "ToResult" || !IsGeneralToResult(method.OriginalDefinition))
            return;

        if (method.TypeArguments.Length != 1 || !IsRailwayType(method.TypeArguments[0]))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            invocation.Syntax.GetLocation(),
            method.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }

    /// <summary>True for <c>Railway.ToResultExtensions.ToResult&lt;T&gt;(this T value)</c>.</summary>
    private static bool IsGeneralToResult(IMethodSymbol method) =>
        method.IsExtensionMethod
        && method.TypeParameters.Length == 1
        && method.Parameters.Length == 1
        && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, method.TypeParameters[0])
        && method.ContainingType is { Name: "ToResultExtensions" } containing
        && IsRailwayNamespace(containing.ContainingNamespace);

    /// <summary>Result, Result&lt;T&gt;, Ok, Ok&lt;T&gt;, Error or any type deriving from Error.</summary>
    private static bool IsRailwayType(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
            return false;

        if (IsRailwayNamespace(named.ContainingNamespace) && named.Name is "Result" or "Ok")
            return true;

        for (INamedTypeSymbol? t = named; t is not null; t = t.BaseType)
        {
            if (t.Name == "Error" && IsRailwayNamespace(t.ContainingNamespace))
                return true;
        }

        return false;
    }

    private static bool IsRailwayNamespace(INamespaceSymbol? ns) =>
        ns is { Name: "Railway" } && ns.ContainingNamespace is { IsGlobalNamespace: true };
}
