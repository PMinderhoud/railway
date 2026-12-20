using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Railway.CodeFixes;

namespace Railway.Generators.Tests;

public class OptionalContextCodeFixTests
{
    private static CSharpCodeFixTest<OptionalContextAnalyzer, OptionalContextCodeFix, DefaultVerifier> Create(
        string source, string fixedSource, params DiagnosticResult[] expected)
    {
        var test = new CSharpCodeFixTest<OptionalContextAnalyzer, OptionalContextCodeFix, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(OptionalContextAnalyzerTests.Stubs);
        test.TestState.Sources.Add(source);
        test.TestState.ExpectedDiagnostics.AddRange(expected);
        test.FixedState.Sources.Add(OptionalContextAnalyzerTests.Stubs);
        test.FixedState.Sources.Add(fixedSource);
        return test;
    }

    private static DiagnosticResult Missing(int location, string context, string valueType, string root) =>
        OptionalContextAnalyzerTests.Missing(location, context, valueType, root);

    [Fact]
    public async Task Adds_only_the_chosen_type()
    {
        var test = Create("""
            using System.Text.Json.Serialization;
            [{|#0:JsonSerializable(typeof(Patch))|}]
            sealed class AppJson : StubContext { }
            """, """
            using System.Text.Json.Serialization;
            [{|#0:JsonSerializable(typeof(Patch))|}]
            [JsonSerializable(typeof(int?))]
            sealed class AppJson : StubContext { }
            """,
            Missing(0, "AppJson", "string", "Patch"),
            Missing(0, "AppJson", "int?", "Patch"));
        test.FixedState.ExpectedDiagnostics.Add(Missing(0, "AppJson", "string", "Patch"));
        test.CodeActionEquivalenceKey = "Add [JsonSerializable(typeof(int?))]";
        test.CodeFixTestBehaviors = CodeFixTestBehaviors.FixOne | CodeFixTestBehaviors.SkipFixAllCheck;
        await test.RunAsync();
    }

    [Fact]
    public async Task Fix_all_adds_every_missing_type_in_one_pass()
    {
        var test = Create("""
            using System.Text.Json.Serialization;
            [{|#0:JsonSerializable(typeof(Patch))|}]
            sealed class AppJson : StubContext { }
            [{|#1:JsonSerializable(typeof(Move))|}]
            sealed class OtherJson : StubContext { }
            """, """
            using System.Text.Json.Serialization;
            [JsonSerializable(typeof(Patch))]
            [JsonSerializable(typeof(string))]
            [JsonSerializable(typeof(int?))]
            sealed class AppJson : StubContext { }
            [JsonSerializable(typeof(Move))]
            [JsonSerializable(typeof(Address))]
            sealed class OtherJson : StubContext { }
            """,
            Missing(0, "AppJson", "string", "Patch"),
            Missing(0, "AppJson", "int?", "Patch"),
            Missing(1, "OtherJson", "Address", "Move"));
        // One at a time, each fix goes right below the attribute with the warning; together, they are sorted.
        test.BatchFixedState.Sources.Add(OptionalContextAnalyzerTests.Stubs);
        test.BatchFixedState.Sources.Add("""
            using System.Text.Json.Serialization;
            [JsonSerializable(typeof(Patch))]
            [JsonSerializable(typeof(int?))]
            [JsonSerializable(typeof(string))]
            sealed class AppJson : StubContext { }
            [JsonSerializable(typeof(Move))]
            [JsonSerializable(typeof(Address))]
            sealed class OtherJson : StubContext { }
            """);
        test.NumberOfIncrementalIterations = 3;
        test.NumberOfFixAllIterations = 1;
        await test.RunAsync();
    }

    [Fact]
    public Task Qualifies_a_type_whose_namespace_is_not_imported() => Create("""
        namespace Shop.Models
        {
            public sealed record Price(decimal Amount);
            public sealed record PricePatch(Railway.Optional<System.Collections.Generic.List<Price>> Prices);
        }

        namespace Shop.Json
        {
            [{|#0:System.Text.Json.Serialization.JsonSerializable(typeof(Models.PricePatch))|}]
            sealed class AppJson : StubContext { }
        }
        """, """
        namespace Shop.Models
        {
            public sealed record Price(decimal Amount);
            public sealed record PricePatch(Railway.Optional<System.Collections.Generic.List<Price>> Prices);
        }

        namespace Shop.Json
        {
            [System.Text.Json.Serialization.JsonSerializable(typeof(Models.PricePatch))]
            [System.Text.Json.Serialization.JsonSerializable(typeof(System.Collections.Generic.List<Models.Price>))]
            sealed class AppJson : StubContext { }
        }
        """,
        Missing(0, "AppJson", "List<Price>", "PricePatch")).RunAsync();

    [Fact]
    public Task Keeps_comments_and_indentation() => Create("""
        using System.Text.Json.Serialization;
        static class Outer
        {
            /// <summary>The context.</summary>
            [{|#0:JsonSerializable(typeof(Move))|}] // the move
            sealed class AppJson : StubContext { }
        }
        """, """
        using System.Text.Json.Serialization;
        static class Outer
        {
            /// <summary>The context.</summary>
            [JsonSerializable(typeof(Move))] // the move
            [JsonSerializable(typeof(Address))]
            sealed class AppJson : StubContext { }
        }
        """,
        Missing(0, "AppJson", "Address", "Move")).RunAsync();

    [Fact]
    public Task Stays_on_the_line_when_the_class_does() => Create("""
        using System.Text.Json.Serialization;
        [{|#0:JsonSerializable(typeof(Move))|}] sealed class AppJson : StubContext { }
        """, """
        using System.Text.Json.Serialization;
        [JsonSerializable(typeof(Move))][JsonSerializable(typeof(Address))] sealed class AppJson : StubContext { }
        """,
        Missing(0, "AppJson", "Address", "Move")).RunAsync();
}
