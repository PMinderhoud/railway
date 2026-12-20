using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace Railway.Generators.Tests;

public class OptionalContextAnalyzerTests
{
    // Railway's Optional, with its converter attribute, and a base for contexts: the JSON source generator does not run in
    // this test, so each context implements the members it would generate.
    internal const string Stubs = """
        using System;
        using System.Collections.Generic;
        using System.Text.Json;
        using System.Text.Json.Serialization;
        using System.Text.Json.Serialization.Metadata;

        namespace Railway
        {
            public sealed class OptionalJsonConverterFactory : JsonConverterFactory
            {
                public override bool CanConvert(Type t) => true;
                public override JsonConverter? CreateConverter(Type t, JsonSerializerOptions o) => null;
            }

            [JsonConverter(typeof(OptionalJsonConverterFactory))]
            public readonly struct Optional<T> { }
        }

        public abstract class StubContext : JsonSerializerContext
        {
            protected StubContext() : base(null) { }
            public override JsonTypeInfo? GetTypeInfo(Type type) => null;
            protected override JsonSerializerOptions? GeneratedSerializerOptions => null;
        }

        public sealed record Address(string Street);
        public sealed record Patch(Railway.Optional<string?> Nickname, Railway.Optional<int?> Age);
        public sealed record PatchWithPlainName(Railway.Optional<string?> Nickname, string Name);
        public sealed record Move(Railway.Optional<Address> Home);
        public sealed record Batch(List<Patch> Patches, Dictionary<string, Move> Moves);
        """;

    private static Task VerifyAsync(string source, params DiagnosticResult[] expected)
    {
        var test = new CSharpAnalyzerTest<OptionalContextAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(Stubs);
        test.TestState.Sources.Add(source);
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }

    internal static DiagnosticResult Missing(int location, string context, string valueType, string root) =>
        new DiagnosticResult(OptionalContextAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(location).WithArguments(context, valueType, root);

    [Fact]
    public Task Warns_for_each_value_type_the_context_lacks() => VerifyAsync("""
        using System.Text.Json.Serialization;
        [{|#0:JsonSerializable(typeof(Patch))|}]
        sealed class AppJson : StubContext { }
        """,
        Missing(0, "AppJson", "string", "Patch"),
        Missing(0, "AppJson", "int?", "Patch"));

    [Fact]
    public Task No_warning_when_the_value_types_are_listed() => VerifyAsync("""
        using System.Text.Json.Serialization;
        [JsonSerializable(typeof(Patch))]
        [JsonSerializable(typeof(string))]
        [JsonSerializable(typeof(int?))]
        sealed class AppJson : StubContext { }
        """);

    [Fact]
    public Task No_warning_when_the_value_type_is_reachable_through_a_plain_property() => VerifyAsync("""
        using System.Text.Json.Serialization;
        [JsonSerializable(typeof(PatchWithPlainName))]
        sealed class AppJson : StubContext { }
        """);

    [Fact]
    public Task Int_and_nullable_int_are_different_types() => VerifyAsync("""
        using System.Text.Json.Serialization;
        [{|#0:JsonSerializable(typeof(Patch))|}]
        [JsonSerializable(typeof(string))]
        [JsonSerializable(typeof(int))]
        sealed class AppJson : StubContext { }
        """,
        Missing(0, "AppJson", "int?", "Patch"));

    [Fact]
    public Task Follows_collections_dictionaries_and_nested_objects() => VerifyAsync("""
        using System.Text.Json.Serialization;
        [{|#0:JsonSerializable(typeof(Batch))|}]
        [JsonSerializable(typeof(string))]
        [JsonSerializable(typeof(int?))]
        sealed class AppJson : StubContext { }
        """,
        Missing(0, "AppJson", "Address", "Batch"));

    [Fact]
    public Task An_object_value_type_is_covered_once_listed() => VerifyAsync("""
        using System.Text.Json.Serialization;
        [JsonSerializable(typeof(Move))]
        [JsonSerializable(typeof(Address))]
        sealed class AppJson : StubContext { }
        """);

    [Fact]
    public Task Ignores_classes_that_are_not_contexts_and_contexts_without_Optional() => VerifyAsync("""
        using System.Text.Json.Serialization;
        [JsonSerializable(typeof(Address))]
        sealed class PlainJson : StubContext { }
        sealed class NotAContext { public Railway.Optional<string> Name { get; set; } }
        """);
}
