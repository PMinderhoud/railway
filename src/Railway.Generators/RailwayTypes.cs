using Microsoft.CodeAnalysis;

namespace Railway.Generators;

internal static class RailwayTypes
{
    /// <summary>Result, Result&lt;T&gt;, Ok, Ok&lt;T&gt;, Error or any type deriving from Error.</summary>
    public static bool IsRailwayType(ITypeSymbol type)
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

    /// <summary>True for <c>Railway.Result&lt;T&gt;</c> itself.</summary>
    public static bool IsGenericResult(INamedTypeSymbol type) =>
        type.Name == "Result"
        && type.TypeArguments.Length == 1
        && IsRailwayNamespace(type.ContainingNamespace);

    /// <summary>True for <c>Railway.Optional&lt;T&gt;</c> itself.</summary>
    public static bool IsOptional(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Optional", TypeArguments.Length: 1 }
        && IsRailwayNamespace(type.ContainingNamespace);

    /// <summary>Optional&lt;T&gt;, Set&lt;T&gt; or Unset: the types an Optional is made of.</summary>
    public static bool IsOptionalCase(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Optional" or "Set" or "Unset" }
        && IsRailwayNamespace(type.ContainingNamespace);

    public static bool IsRailwayNamespace(INamespaceSymbol? ns) =>
        ns is { Name: "Railway" } && ns.ContainingNamespace is { IsGlobalNamespace: true };
}
