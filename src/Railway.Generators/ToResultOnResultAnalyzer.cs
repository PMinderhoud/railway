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
        description: "Calling the general ToResult<T>(this T) on a Result, Ok or Error wraps it a second time. Return an Ok or Error directly, or use the value as it is.",
        helpLinkUri: "https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP001.md");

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

        if (method.Name != "ToResult" || !IsDeclaredInToResultExtensions(method))
            return;

        // Judge by what the call produces, which is the same for classic extension methods and
        // C# 14 extension blocks: a Result<X> whose X is itself a Railway type got wrapped twice.
        if (method.ReturnType is not INamedTypeSymbol returned
            || !RailwayTypes.IsGenericResult(returned)
            || !RailwayTypes.IsRailwayType(returned.TypeArguments[0]))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            invocation.Syntax.GetLocation(),
            returned.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }

    /// <summary>
    /// True for a member of <c>Railway.ToResultExtensions</c>, directly or inside one of its
    /// extension blocks.
    /// </summary>
    private static bool IsDeclaredInToResultExtensions(IMethodSymbol method)
    {
        for (INamedTypeSymbol? type = method.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.Name == "ToResultExtensions" && RailwayTypes.IsRailwayNamespace(type.ContainingNamespace))
                return true;
        }

        return false;
    }
}
