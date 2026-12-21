using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Railway.Generators;

/// <summary>
/// ROP006: a lambda passed to <c>Check</c> or <c>Bind</c> (or their async forms) only checks a rule: it returns an error
/// when a condition holds, and otherwise the result it was given. That is what <c>Ensure</c> is for, which says so at
/// the call. The diagnostic's additional locations are the condition and the error, for the code fix.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RuleAsStepAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ROP006";

    /// <summary>The method to call instead: Ensure or EnsureAsync.</summary>
    public const string MethodProperty = "Method";

    /// <summary>"true" when the error is returned when the condition holds, so the rule is its negation.</summary>
    public const string NegateProperty = "Negate";

    /// <summary>"true" when the error must be built by a function of the value, not passed as it is.</summary>
    public const string ErrorFunctionProperty = "ErrorFunction";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "A rule is written as a step",
        messageFormat: "This lambda checks a rule; use '{0}' with the condition and the error",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A lambda that returns an error when a condition holds, and otherwise the result it was given, checks a rule. Ensure and EnsureAsync take the rule and the error directly, which reads as what it is.",
        helpLinkUri: "https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP006.md");

    private static readonly ImmutableHashSet<string> Methods = ImmutableHashSet.Create("Check", "CheckAsync", "Bind", "BindAsync");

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
        if (!Methods.Contains(method.Name) || !IsPipelineMethod(method))
            return;

        if (invocation.Syntax is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } call
            || call.ArgumentList.Arguments.Count != 1
            || call.ArgumentList.Arguments[0].Expression is not LambdaExpressionSyntax lambda
            || Branches(lambda) is not var (condition, whenTrue, whenFalse))
        {
            return;
        }

        // Sync: Ensure. Async, with the await in the condition: EnsureAsync, whose rule returns a Task<bool>.
        var isAsync = lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);
        if (isAsync != method.Name.EndsWith("Async", System.StringComparison.Ordinal)
            || isAsync != HasAwait(condition) || HasAwait(whenTrue) || HasAwait(whenFalse))
        {
            return;
        }

        var model = invocation.SemanticModel!;
        if (model.GetSymbolInfo(lambda, context.CancellationToken).Symbol is not IMethodSymbol function)
            return;

        var parameters = function.Parameters;
        bool negate;
        ExpressionSyntax error;
        if (IsError(model, whenTrue, context) && IsSuccess(model, whenFalse, parameters, context))
            (negate, error) = (true, whenTrue);
        else if (IsSuccess(model, whenTrue, parameters, context) && IsError(model, whenFalse, context))
            (negate, error) = (false, whenFalse);
        else
            return;

        // A variable the condition declares, as in `x is { Code: var code }`, does not reach the error in its own lambda.
        var declared = condition.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>()
            .Select(d => model.GetDeclaredSymbol(d, context.CancellationToken))
            .Where(local => local is not null)
            .ToImmutableHashSet(SymbolEqualityComparer.Default);
        if (declared.Count > 0 && error.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
                .Any(name => declared.Contains(model.GetSymbolInfo(name, context.CancellationToken).Symbol)))
        {
            return;
        }

        // Ensure returns the result it was called on; Check does too, Bind only when the value stays the same.
        if (Receiver(invocation) is not { Type: { } receiverType } || invocation.Type is not { } returned
            || !SymbolEqualityComparer.Default.Equals(WithoutTask(receiverType), WithoutTask(returned)))
        {
            return;
        }

        var ensure = isAsync ? "EnsureAsync" : "Ensure";
        var properties = ImmutableDictionary<string, string?>.Empty
            .Add(MethodProperty, ensure)
            .Add(NegateProperty, negate ? "true" : "false")
            .Add(ErrorFunctionProperty, NeedsFunction(model, error, parameters, context) ? "true" : "false");
        context.ReportDiagnostic(Diagnostic.Create(
            Rule, lambda.GetLocation(), [condition.GetLocation(), error.GetLocation()], properties, ensure));
    }

    /// <summary>
    /// The condition and both outcomes of <c>x =&gt; cond ? a : b</c>, <c>{ return cond ? a : b; }</c>,
    /// <c>{ if (cond) return a; return b; }</c> or <c>{ if (cond) return a; else return b; }</c>.
    /// </summary>
    private static (ExpressionSyntax Condition, ExpressionSyntax WhenTrue, ExpressionSyntax WhenFalse)? Branches(LambdaExpressionSyntax lambda)
    {
        if (lambda.ExpressionBody is { } body)
            return FromConditional(body);

        var statements = lambda.Block?.Statements ?? default;
        return statements.Count switch
        {
            1 when statements[0] is ReturnStatementSyntax { Expression: { } returned } => FromConditional(returned),
            1 when statements[0] is IfStatementSyntax { Else: { } otherwise } branch
                && Returned(branch.Statement) is { } a && Returned(otherwise.Statement) is { } b => (branch.Condition, a, b),
            2 when statements[0] is IfStatementSyntax { Else: null } branch
                && Returned(branch.Statement) is { } a && statements[1] is ReturnStatementSyntax { Expression: { } b } => (branch.Condition, a, b),
            _ => null,
        };

        static ExpressionSyntax? Returned(StatementSyntax statement) => statement switch
        {
            ReturnStatementSyntax { Expression: { } returned } => returned,
            BlockSyntax { Statements.Count: 1 } block when block.Statements[0] is ReturnStatementSyntax { Expression: { } returned } => returned,
            _ => null,
        };

        static (ExpressionSyntax, ExpressionSyntax, ExpressionSyntax)? FromConditional(ExpressionSyntax expression)
        {
            while (expression is ParenthesizedExpressionSyntax parenthesized)
                expression = parenthesized.Expression;
            return expression is ConditionalExpressionSyntax conditional
                ? (conditional.Condition, conditional.WhenTrue, conditional.WhenFalse)
                : null;
        }
    }

    /// <summary>An await outside a nested lambda.</summary>
    private static bool HasAwait(SyntaxNode node) =>
        node.DescendantNodesAndSelf(n => n is not AnonymousFunctionExpressionSyntax).OfType<AwaitExpressionSyntax>().Any();

    private static bool IsError(SemanticModel model, ExpressionSyntax expression, OperationAnalysisContext context) =>
        Value(model, expression, context)?.Type is INamedTypeSymbol type && IsErrorType(type);

    /// <summary>
    /// <c>Result.Success</c>, or the lambda's own value as it came in: <c>x</c>, <c>x.ToResult()</c> or <c>new Ok&lt;T&gt;(x)</c>.
    /// </summary>
    private static bool IsSuccess(
        SemanticModel model, ExpressionSyntax expression, ImmutableArray<IParameterSymbol> parameters, OperationAnalysisContext context)
    {
        bool IsTheValue(IOperation? operation) =>
            parameters.Length == 1 && Strip(operation) is IParameterReferenceOperation reference
            && SymbolEqualityComparer.Default.Equals(reference.Parameter, parameters[0]);

        return Value(model, expression, context) switch
        {
            IPropertyReferenceOperation { Property: { Name: "Success", IsStatic: true } property } =>
                property.ContainingType is { Name: "Result", TypeArguments.Length: 0 } result && RailwayTypes.IsRailwayNamespace(result.ContainingNamespace),
            IInvocationOperation { TargetMethod.Name: "ToResult" } toResult =>
                RailwayTypes.IsRailwayNamespace(toResult.TargetMethod.ContainingNamespace ?? toResult.TargetMethod.ContainingType?.ContainingNamespace)
                && toResult.Arguments.Length == (toResult.Instance is null ? 1 : 0)
                && IsTheValue(Receiver(toResult)),
            IObjectCreationOperation { Constructor.ContainingType: { Name: "Ok", TypeArguments.Length: 1 } ok, Arguments.Length: 1 } creation =>
                RailwayTypes.IsRailwayNamespace(ok.ContainingNamespace) && IsTheValue(creation.Arguments[0].Value),
            var other => IsTheValue(other),
        };
    }

    /// <summary>
    /// The error must be built by a function, so it is still built only when the rule fails, unless it already exists: in a
    /// local, a field, or a parameter outside the lambda.
    /// </summary>
    private static bool NeedsFunction(
        SemanticModel model, ExpressionSyntax error, ImmutableArray<IParameterSymbol> parameters, OperationAnalysisContext context) =>
        Value(model, error, context) switch
        {
            ILocalReferenceOperation or IFieldReferenceOperation { Instance: null or IInstanceReferenceOperation } => false,
            IParameterReferenceOperation reference => parameters.Contains(reference.Parameter, SymbolEqualityComparer.Default),
            _ => true,
        };

    private static IOperation? Value(SemanticModel model, ExpressionSyntax expression, OperationAnalysisContext context) =>
        Strip(model.GetOperation(expression, context.CancellationToken));

    /// <summary>Looks through implicit conversions, user-defined or into a union, to the value converted.</summary>
    private static IOperation? Strip(IOperation? operation)
    {
        while (true)
        {
            switch (operation)
            {
                case IConversionOperation { IsImplicit: true } conversion:
                    operation = conversion.Operand;
                    break;
                case IObjectCreationOperation { IsImplicit: true, Arguments.Length: 1 } creation:
                    operation = creation.Arguments[0].Value;
                    break;
                default:
                    return operation;
            }
        }
    }

    private static bool IsErrorType(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
        {
            if (t.Name == "Error" && RailwayTypes.IsRailwayNamespace(t.ContainingNamespace))
                return true;
        }

        return false;
    }

    /// <summary>The result inside a Task, or the type itself.</summary>
    private static ITypeSymbol WithoutTask(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Task", TypeArguments.Length: 1 } task
        && task.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks"
            ? task.TypeArguments[0]
            : type;

    /// <summary>The receiver of an instance call, or of an extension call written as one (classic or extension block).</summary>
    private static IOperation? Receiver(IInvocationOperation call) =>
        Strip(call.Instance ?? (call.Arguments.Length > 0 ? call.Arguments[0].Value : null));

    /// <summary>A member of <c>Railway.ResultPipelineExtensions</c>, directly or inside one of its extension blocks.</summary>
    private static bool IsPipelineMethod(IMethodSymbol method)
    {
        for (INamedTypeSymbol? type = method.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.Name == "ResultPipelineExtensions" && RailwayTypes.IsRailwayNamespace(type.ContainingNamespace))
                return true;
        }

        return false;
    }
}
