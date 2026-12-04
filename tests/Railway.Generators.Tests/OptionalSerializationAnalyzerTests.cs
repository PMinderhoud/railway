using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace Railway.Generators.Tests;

public class OptionalSerializationAnalyzerTests
{
    private const string Stubs = """
        using System;
        using System.Collections.Generic;
        using System.Text.Json;
        using System.Text.Json.Serialization;
        using System.Text.Json.Serialization.Metadata;

        namespace Railway { public readonly struct Optional<T> { } }

        public sealed record Patch(Railway.Optional<string?> Nickname);
        public sealed record Order(int Id, List<Patch> Changes);
        public sealed record Plain(string Name);

        // Stands in for a source-generated context: the generator does not run in this test.
        public sealed class AppJson : JsonSerializerContext
        {
            public AppJson() : base(null) { }
            public static AppJson Default { get; } = new();
            public JsonTypeInfo<Patch> Patch => null!;
            public override JsonTypeInfo? GetTypeInfo(Type type) => null;
            protected override JsonSerializerOptions? GeneratedSerializerOptions => null;
        }
        """;

    private static Task VerifyAsync(string source, params DiagnosticResult[] expected)
    {
        var test = new CSharpAnalyzerTest<OptionalSerializationAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(Stubs);
        test.TestState.Sources.Add(source);
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }

    private static DiagnosticResult Expected(int location, string type, string how) =>
        new DiagnosticResult(OptionalSerializationAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(location).WithArguments(type, how);

    [Fact]
    public Task Warns_without_options() => VerifyAsync("""
        using System.Text.Json;
        class C
        {
            void M(Patch patch)
            {
                _ = {|#0:JsonSerializer.Serialize(patch)|};
                _ = {|#1:JsonSerializer.Serialize(patch, (JsonSerializerOptions?)null)|};
                _ = {|#2:JsonSerializer.SerializeToUtf8Bytes(patch)|};
            }
        }
        """,
        Expected(0, "Patch", "without JSON options"),
        Expected(1, "Patch", "without JSON options"),
        Expected(2, "Patch", "without JSON options"));

    [Fact]
    public Task Warns_through_a_source_generated_context_directly() => VerifyAsync("""
        using System.Text.Json;
        class C
        {
            void M(Patch patch)
            {
                _ = {|#0:JsonSerializer.Serialize(patch, AppJson.Default.Patch)|};
                _ = {|#1:JsonSerializer.Serialize(patch, typeof(Patch), AppJson.Default)|};
            }
        }
        """,
        Expected(0, "Patch", "through a source-generated context directly"),
        Expected(1, "Patch", "through a source-generated context directly"));

    [Fact]
    public Task Warns_for_HttpClient_writes_without_options() => VerifyAsync("""
        using System.Net.Http;
        using System.Net.Http.Json;
        using System.Threading.Tasks;
        class C
        {
            async Task M(HttpClient http, Patch patch)
            {
                _ = await {|#0:http.PatchAsJsonAsync("contacts/1", patch)|};
                _ = await {|#1:http.PostAsJsonAsync("contacts", patch, AppJson.Default.Patch)|};
            }
        }
        """,
        Expected(0, "Patch", "without JSON options"),
        Expected(1, "Patch", "through a source-generated context directly"));

    [Fact]
    public Task Warns_for_an_Optional_deeper_in_the_type() => VerifyAsync("""
        using System.Collections.Generic;
        using System.Text.Json;
        class C
        {
            void M(Order order, List<Patch> patches)
            {
                _ = {|#0:JsonSerializer.Serialize(order)|};
                _ = {|#1:JsonSerializer.Serialize(patches)|};
            }
        }
        """,
        Expected(0, "Order", "without JSON options"),
        Expected(1, "List<Patch>", "without JSON options"));

    [Fact]
    public Task No_warning_with_options_or_a_contract_from_options() => VerifyAsync("""
        using System.Net.Http;
        using System.Net.Http.Json;
        using System.Text.Json;
        using System.Text.Json.Serialization.Metadata;
        using System.Threading.Tasks;
        class C
        {
            async Task M(Patch patch, JsonSerializerOptions options, HttpClient http)
            {
                _ = JsonSerializer.Serialize(patch, options);
                _ = JsonSerializer.Serialize(patch, (JsonTypeInfo<Patch>)options.GetTypeInfo(typeof(Patch)));
                _ = await http.PatchAsJsonAsync("contacts/1", patch, options);
            }
        }
        """);

    [Fact]
    public Task No_warning_for_reading_or_for_a_type_without_Optional() => VerifyAsync("""
        using System.Text.Json;
        class C
        {
            void M(string json, Plain plain)
            {
                _ = JsonSerializer.Deserialize<Patch>(json);
                _ = JsonSerializer.Deserialize(json, AppJson.Default.Patch);
                _ = JsonSerializer.Serialize(plain);
            }
        }
        """);
}
