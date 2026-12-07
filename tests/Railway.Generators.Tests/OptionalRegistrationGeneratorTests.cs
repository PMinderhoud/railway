using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Railway.Generators.Tests;

public class OptionalRegistrationGeneratorTests
{
    // Stand-ins for Railway's types, enough to resolve Optional<T> and the registry.
    private const string Stubs = """
        namespace Railway
        {
            public readonly struct Optional<T> { }
            public static class OptionalJsonConverters { public static void Register<T>() { } }
        }
        """;

    private static (string? Generated, Compilation Output) Run(string source, bool withRegistry = true)
    {
        var trees = new List<SyntaxTree> { CSharpSyntaxTree.ParseText(source) };
        trees.Add(CSharpSyntaxTree.ParseText(withRegistry ? Stubs : "namespace Railway { public readonly struct Optional<T> { } }"));
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location));
        var compilation = CSharpCompilation.Create("App", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OptionalRegistrationGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        var result = driver.GetRunResult();
        return (result.GeneratedTrees.SingleOrDefault()?.ToString(), output);
    }

    [Fact]
    public void Registers_every_closed_Optional_once_in_a_module_initializer()
    {
        var (generated, output) = Run("""
            using Railway;
            using System.Collections.Generic;
            public record Patch(Optional<string?> Name, Optional<string> Alias, Optional<int?> Age, Optional<int> Visits);
            public class Other { public Optional<List<Patch>> Items { get; set; } public Optional<(int, string)> Pair; }
            """);

        Assert.NotNull(generated);
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", generated);
        Assert.Equal(1, Count(generated, "Register<string>()"));      // string and string? are one runtime type
        Assert.Contains("Register<int?>()", generated);
        Assert.Contains("Register<int>()", generated);
        Assert.Contains("Register<global::System.Collections.Generic.List<global::Patch>>()", generated);
        Assert.Contains("Register<(int, string)>()", generated);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Skips_a_value_type_the_generated_class_cannot_see()
    {
        var (generated, output) = Run("""
            using Railway;
            using System.Collections.Generic;
            public static class Endpoints
            {
                private sealed record Address(string City);
                private sealed record Patch(Optional<Address> Address, Optional<List<Address>> Addresses, Optional<string> Name);
            }
            """);

        Assert.NotNull(generated);
        Assert.DoesNotContain("Address", generated);
        Assert.Contains("Register<string>()", generated);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Skips_an_Optional_with_an_open_type_parameter()
    {
        var (generated, _) = Run("""
            using Railway;
            public class Holder<T> { public Optional<T> Value { get; set; } public Optional<T[]> Values { get; set; } }
            """);

        Assert.Null(generated);
    }

    [Fact]
    public void Generates_nothing_without_an_Optional()
    {
        var (generated, _) = Run("public record Plain(string Name);");
        Assert.Null(generated);
    }

    [Fact]
    public void Generates_nothing_when_Railway_has_no_registry()
    {
        // An older Railway without OptionalJsonConverters: registering would not compile.
        var (generated, _) = Run("using Railway; public record Patch(Optional<int> Age);", withRegistry: false);
        Assert.Null(generated);
    }

    [Fact]
    public void Ignores_a_type_named_Optional_in_another_namespace()
    {
        var (generated, _) = Run("""
            namespace Mine { public struct Optional<T> { } }
            public record Patch(Mine.Optional<int> Age);
            """);

        Assert.Null(generated);
    }

    private static int Count(string text, string part) => text.Split(part).Length - 1;
}
