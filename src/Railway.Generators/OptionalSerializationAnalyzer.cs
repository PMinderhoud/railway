using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Railway.Generators;

/// <summary>
/// ROP004: a type that contains an <c>Optional&lt;T&gt;</c> is written as JSON in a way that cannot leave an Unset
/// property out: without any options, or through a source-generated context's contract directly. An Unset property then
/// throws at runtime, by design, instead of being sent as <c>null</c>. Options with <c>WithOptionalSupport()</c> fix it.
/// When options are passed, the analyzer cannot see what is in them, so it stays silent. Reading is always fine.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OptionalSerializationAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ROP004";

    private const string WithoutOptions = "without JSON options";

    private const string ThroughContext = "through a source-generated context directly";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "A type with an Optional is written without WithOptionalSupport()",
        messageFormat: "'{0}' contains an Optional, but is written {1}, so an Unset property throws; write it with JSON options that have WithOptionalSupport()",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An Unset Optional must be left out of the JSON, because null means something else in a PATCH. Only options with WithOptionalSupport() leave it out; without them, writing an Unset throws.",
        helpLinkUri: "https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP004.md");

    private static readonly ImmutableHashSet<string> SerializerMethods = ImmutableHashSet.Create(
        "Serialize", "SerializeAsync", "SerializeToUtf8Bytes", "SerializeToElement", "SerializeToDocument", "SerializeToNode");

    private static readonly ImmutableHashSet<string> HttpClientMethods = ImmutableHashSet.Create(
        "PostAsJsonAsync", "PutAsJsonAsync", "PatchAsJsonAsync");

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
        if (!IsJsonWrite(method))
            return;

        if (WrittenType(invocation) is not { } written || !ContainsOptional(written, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default), 0))
            return;

        string? how = null;
        foreach (var argument in invocation.Arguments)
        {
            var type = argument.Parameter?.Type;
            if (type is null)
                continue;

            if (IsType(type, "JsonSerializerOptions", "System.Text.Json"))
                how = argument.ArgumentKind == ArgumentKind.DefaultValue || IsNull(argument.Value) ? WithoutOptions : null;
            else if (InheritsFrom(type, "JsonSerializerContext") || (IsType(type, "JsonTypeInfo", "System.Text.Json.Serialization.Metadata") && ComesFromAContext(argument.Value)))
                how = ThroughContext;
            else if (IsType(type, "JsonTypeInfo", "System.Text.Json.Serialization.Metadata"))
                return;   // a contract from options, such as options.GetTypeInfo(...): those options decide
            else
                continue;

            if (how is null)
                return;
            break;
        }

        // An overload with neither options nor a contract, such as JsonSerializer.Serialize(value).
        how ??= WithoutOptions;
        context.ReportDiagnostic(Diagnostic.Create(
            Rule, invocation.Syntax.GetLocation(), written.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), how));
    }

    private static bool IsJsonWrite(IMethodSymbol method) =>
        (SerializerMethods.Contains(method.Name) && IsType(method.ContainingType, "JsonSerializer", "System.Text.Json"))
        || (HttpClientMethods.Contains(method.Name) && IsType(method.ContainingType, "HttpClientJsonExtensions", "System.Net.Http.Json"));

    /// <summary>The type of the value being written: the argument for the <c>value</c> parameter.</summary>
    private static ITypeSymbol? WrittenType(IInvocationOperation invocation)
    {
        var value = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Name == "value")?.Value;
        while (value is IConversionOperation { IsImplicit: true } conversion)
            value = conversion.Operand;
        return value?.Type;
    }

    private static bool ComesFromAContext(IOperation value)
    {
        while (value is IConversionOperation conversion)
            value = conversion.Operand;
        return value is IPropertyReferenceOperation property && InheritsFrom(property.Property.ContainingType, "JsonSerializerContext");
    }

    /// <summary>True when the type, a member's type or a type argument, at any depth, is an Optional.</summary>
    private static bool ContainsOptional(ITypeSymbol type, HashSet<ITypeSymbol> seen, int depth)
    {
        if (depth > 6 || !seen.Add(type))
            return false;
        if (RailwayTypes.IsOptional(type))
            return true;

        switch (type)
        {
            case IArrayTypeSymbol array:
                return ContainsOptional(array.ElementType, seen, depth + 1);
            case INamedTypeSymbol named:
                if (named.TypeArguments.Any(argument => ContainsOptional(argument, seen, depth + 1)))
                    return true;
                if (IsFrameworkType(named))
                    return false;
                return named.GetMembers()
                    .Where(member => !member.IsStatic && member.DeclaredAccessibility == Accessibility.Public)
                    .Select(member => member switch
                    {
                        IPropertySymbol property => property.Type,
                        IFieldSymbol field => field.Type,
                        _ => null,
                    })
                    .Any(memberType => memberType is not null && ContainsOptional(memberType, seen, depth + 1));
            default:
                return false;
        }
    }

    private static bool IsFrameworkType(INamedTypeSymbol type)
    {
        var name = type.ContainingNamespace?.ToDisplayString() ?? "";
        return name == "System" || name.StartsWith("System.", System.StringComparison.Ordinal)
            || name.StartsWith("Microsoft.", System.StringComparison.Ordinal);
    }

    private static bool IsNull(IOperation value)
    {
        while (value is IConversionOperation conversion)
            value = conversion.Operand;
        return value is ILiteralOperation { ConstantValue: { HasValue: true, Value: null } };
    }

    private static bool IsType(ITypeSymbol? type, string name, string ns) =>
        type is not null && type.Name == name && type.ContainingNamespace?.ToDisplayString() == ns;

    private static bool InheritsFrom(ITypeSymbol? type, string baseName)
    {
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (t.Name == baseName && t.ContainingNamespace?.ToDisplayString() == "System.Text.Json.Serialization")
                return true;
        }

        return false;
    }
}
