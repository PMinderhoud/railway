using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Railway.Generators;

/// <summary>
/// ROP005: a source-generated <c>JsonSerializerContext</c> serializes a type with an <c>Optional&lt;X&gt;</c>, but never
/// generates the metadata for <c>X</c>. The context's generator does not look inside a type with its own converter, so
/// <c>X</c> is only known when it is listed, or reachable some other way, such as a plain <c>X</c> property elsewhere.
/// At runtime, reading or writing that Optional fails with NotSupportedException.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OptionalContextAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "ROP005";

    /// <summary>The diagnostic property with the fully qualified name of the missing type, for the code fix.</summary>
    public const string ValueTypeProperty = "ValueType";

    private static readonly DiagnosticDescriptor Rule = new(
        id: DiagnosticId,
        title: "A JSON context lacks the value type of an Optional",
        messageFormat: "'{0}' reaches an Optional<{1}> through '{2}', but never generates the JSON metadata for '{1}' itself; add [JsonSerializable(typeof({1}))]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A source-generated JsonSerializerContext does not look inside a type with its own converter, such as Optional<T>. Unless the value type is listed with [JsonSerializable], or reachable some other way, the Optional fails at runtime.",
        helpLinkUri: "https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP005.md");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeContext, SymbolKind.NamedType);
    }

    private static void AnalyzeContext(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!InheritsFromContext(type))
            return;

        var roots = type.GetAttributes()
            .Where(a => IsAttribute(a.AttributeClass, "JsonSerializableAttribute", "System.Text.Json.Serialization"))
            .Select(a => (Attribute: a, Root: a.ConstructorArguments.FirstOrDefault().Value as ITypeSymbol))
            .Where(r => r.Root is not null)
            .ToList();
        if (roots.Count == 0)
            return;

        // Everything the context generates metadata for, and every Optional value type it needs, with the root that leads to it.
        HashSet<ITypeSymbol> reachable = [with(SymbolEqualityComparer.Default)];
        var needed = new List<(ITypeSymbol ValueType, AttributeData Attribute, ITypeSymbol Root)>();
        foreach (var (attribute, root) in roots)
            Walk(root!, reachable, valueType => needed.Add((valueType, attribute, root!)));

        HashSet<ITypeSymbol> reported = [with(SymbolEqualityComparer.Default)];
        foreach (var (valueType, attribute, root) in needed)
        {
            if (reachable.Contains(valueType) || !reported.Add(valueType))
                continue;

            var location = attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation()
                ?? type.Locations.FirstOrDefault();
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                location,
                ImmutableDictionary<string, string?>.Empty.Add(
                    ValueTypeProperty, valueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)),
                type.Name,
                valueType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                root.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    /// <summary>Follows the types the context generates metadata for, as its generator does, and reports each Optional's value type.</summary>
    private static void Walk(ITypeSymbol type, HashSet<ITypeSymbol> reachable, System.Action<ITypeSymbol> needsValueType)
    {
        type = Plain(type);
        if (RailwayTypes.IsOptional(type))
        {
            needsValueType(Plain(((INamedTypeSymbol)type).TypeArguments[0]));
            return;
        }

        if (!reachable.Add(type))
            return;

        switch (type)
        {
            case IArrayTypeSymbol array:
                Walk(array.ElementType, reachable, needsValueType);
                return;
            case INamedTypeSymbol named:
                if (named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
                {
                    Walk(named.TypeArguments[0], reachable, needsValueType);
                    return;
                }

                // A type with its own converter is where the context's generator stops, as it does for Optional.
                if (HasOwnConverter(named) || named.SpecialType != SpecialType.None || named.TypeKind == TypeKind.Enum)
                    return;

                if (CollectionElements(named) is { } elements)
                {
                    foreach (var element in elements)
                        Walk(element, reachable, needsValueType);
                    return;
                }

                if (IsFrameworkType(named))
                    return;

                foreach (var property in named.GetMembers().OfType<IPropertySymbol>())
                {
                    if (property.IsStatic || property.IsIndexer || property.DeclaredAccessibility != Accessibility.Public
                        || property.GetAttributes().Any(a => IsAttribute(a.AttributeClass, "JsonIgnoreAttribute", "System.Text.Json.Serialization")))
                    {
                        continue;
                    }

                    Walk(property.Type, reachable, needsValueType);
                }

                return;
        }
    }

    /// <summary>The element types of a collection: the value type of an IEnumerable, or the key and value of a dictionary.</summary>
    private static ImmutableArray<ITypeSymbol>? CollectionElements(INamedTypeSymbol type)
    {
        var dictionary = type.AllInterfaces.Add(type).FirstOrDefault(i =>
            i.Name is "IDictionary" or "IReadOnlyDictionary" && i.TypeArguments.Length == 2
            && i.ContainingNamespace?.ToDisplayString() == "System.Collections.Generic");
        if (dictionary is not null)
            return dictionary.TypeArguments;

        var enumerable = type.AllInterfaces.Add(type).FirstOrDefault(i =>
            i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);
        return enumerable is null ? null : ImmutableArray.Create(enumerable.TypeArguments[0]);
    }

    /// <summary>
    /// The type without a nullable annotation: string and string? share one piece of metadata. int? stays int?, because
    /// Nullable&lt;int&gt; is a type of its own.
    /// </summary>
    private static ITypeSymbol Plain(ITypeSymbol type) => type.WithNullableAnnotation(NullableAnnotation.None);

    private static bool HasOwnConverter(INamedTypeSymbol type) =>
        type.GetAttributes().Any(a => IsAttribute(a.AttributeClass, "JsonConverterAttribute", "System.Text.Json.Serialization"));

    private static bool IsFrameworkType(INamedTypeSymbol type)
    {
        var name = type.ContainingNamespace?.ToDisplayString() ?? "";
        return name == "System" || name.StartsWith("System.", System.StringComparison.Ordinal)
            || name.StartsWith("Microsoft.", System.StringComparison.Ordinal);
    }

    private static bool InheritsFromContext(INamedTypeSymbol type)
    {
        for (var t = type.BaseType; t is not null; t = t.BaseType)
        {
            if (t.Name == "JsonSerializerContext" && t.ContainingNamespace?.ToDisplayString() == "System.Text.Json.Serialization")
                return true;
        }

        return false;
    }

    private static bool IsAttribute(INamedTypeSymbol? attribute, string name, string ns) =>
        attribute is not null && attribute.Name == name && attribute.ContainingNamespace?.ToDisplayString() == ns;
}
