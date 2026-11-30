using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Railway.Generators;

/// <summary>
/// ROP003: a statement calls something that returns a <c>Result</c>, <c>Result&lt;T&gt;</c>, or a task of one,
/// and does nothing with it. An error on the red track then goes unnoticed: unlike an exception, nothing
/// stops. <c>_ = …</c> marks a result that is ignored on purpose.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IgnoredResultAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ROP003";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "A Result is ignored",
        messageFormat: "The {0} returned by '{1}' is ignored, so an error here goes unnoticed; handle it, return it, or write '_ = ' to ignore it on purpose",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A Result that is not used drops its error silently: the code goes on as if the step succeeded. Chain on it, return it, end it with Match or Switch, or discard it explicitly with '_ = '.",
        helpLinkUri: "https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP003.md");

    /// <summary>Railway methods that return their own receiver unchanged: ignoring their return value loses nothing the receiver does not still hold.</summary>
    private static readonly ImmutableHashSet<string> PassThroughMethods =
        ImmutableHashSet.Create("Tap", "TapAsync", "TapError", "TapErrorAsync");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeStatement, OperationKind.ExpressionStatement);
    }

    private static void AnalyzeStatement(OperationAnalysisContext context)
    {
        var statement = (IExpressionStatementOperation)context.Operation;
        var expression = Unwrap(statement.Operation);

        // `await Save()`: the awaited value is the Result. `Save()` on a Task<Result> drops both.
        var call = expression is IAwaitOperation awaited ? Unwrap(awaited.Operation) : expression;
        if (call is not IInvocationOperation invocation)
            return;

        if (expression.Type is not { } type || Describe(type) is not { } what)
            return;

        if (IsPassThroughOnAVariable(invocation))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            Rule, statement.Syntax.GetLocation(), what, invocation.TargetMethod.Name));
    }

    /// <summary>"Result", "Result&lt;Order&gt;" or "Task&lt;Result&gt;" for a type worth flagging; otherwise null.</summary>
    private static string? Describe(ITypeSymbol type)
    {
        if (IsResult(type))
            return type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } task
            && task.Name is "Task" or "ValueTask"
            && task.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks"
            && IsResult(task.TypeArguments[0]))
        {
            return task.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        }

        return null;
    }

    private static bool IsResult(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Result" } named
        && named.TypeArguments.Length <= 1
        && RailwayTypes.IsRailwayNamespace(named.ContainingNamespace);

    /// <summary>
    /// True for <c>result.Tap(…)</c> or <c>result.TapError(…)</c>, chained any number of times, on a variable,
    /// parameter, field or property: the result is still there, so nothing is lost.
    /// </summary>
    private static bool IsPassThroughOnAVariable(IInvocationOperation invocation)
    {
        IOperation? current = invocation;
        while (current is IInvocationOperation call)
        {
            if (!PassThroughMethods.Contains(call.TargetMethod.Name)
                || !RailwayTypes.IsRailwayNamespace(call.TargetMethod.ContainingType?.ContainingNamespace ?? call.TargetMethod.ContainingNamespace))
            {
                return false;
            }

            current = Unwrap(Receiver(call));
        }

        return current is ILocalReferenceOperation or IParameterReferenceOperation
            or IFieldReferenceOperation or IPropertyReferenceOperation;
    }

    /// <summary>The receiver of an instance call, or of an extension call written as one (classic or extension block).</summary>
    private static IOperation? Receiver(IInvocationOperation call) =>
        call.Instance ?? (call.Arguments.Length > 0 ? call.Arguments[0].Value : null);

    private static IOperation Unwrap(IOperation? operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion)
            operation = conversion.Operand;
        return operation!;
    }
}
