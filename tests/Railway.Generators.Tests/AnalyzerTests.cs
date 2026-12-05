using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace Railway.Generators.Tests;

public class AnalyzerTests
{
    // A stand-in for the Railway types, written without union syntax so the test compiler can read it.
    private const string Stubs = """
        namespace Railway
        {
            public class Error { }
            public class NotFoundError : Error { }
            public class Ok<T> { }
            public struct Result<T> { }
            public struct Result { }

            public static class ToResultExtensions
            {
                public static Result<T> ToResult<T>(this T value) => default;
                public static Result<T> ToResult<T>(this Result<T> result) => result;
            }
        }
        """;

    // The same stand-ins, with ToResult declared in C# 14 extension blocks as the library does.
    private const string ExtensionBlockStubs = """
        namespace Railway
        {
            public class Error { }
            public class NotFoundError : Error { }
            public class Ok<T> { }
            public struct Result<T> { }
            public struct Result { }

            public static class ToResultExtensions
            {
                extension<T>(T value)
                {
                    public Result<T> ToResult() => default;
                }

                extension<T>(Result<T> result)
                {
                    public Result<T> ToResult() => result;
                }
            }
        }
        """;

    private static Task VerifyAsync(string source) => VerifyAsync<ToResultOnResultAnalyzer>(source);

    private static Task VerifyAsync<TAnalyzer>(string source, string stubs = Stubs, params DiagnosticResult[] expected)
        where TAnalyzer : Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(stubs);
        test.TestState.Sources.Add(source);
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }

    [Fact]
    public Task No_warning_for_a_plain_value() => VerifyAsync("""
        using Railway;
        class C { void M() { var r = 5.ToResult(); } }
        """);

    [Fact]
    public Task No_warning_when_the_specific_overload_handles_a_result() => VerifyAsync("""
        using Railway;
        class C { void M(Result<int> r) { var same = r.ToResult(); } }
        """);

    [Fact]
    public Task Warns_for_an_Ok() => VerifyAsync("""
        using Railway;
        class C { void M(Ok<int> ok) { var r = {|ROP001:ok.ToResult()|}; } }
        """);

    [Fact]
    public Task Warns_for_an_error_subclass() => VerifyAsync("""
        using Railway;
        class C { void M(NotFoundError e) { var r = {|ROP001:e.ToResult()|}; } }
        """);

    [Fact]
    public Task No_warning_for_a_bare_type_parameter() => VerifyAsync("""
        using Railway;
        class C { void M<T>(T value) { var r = value.ToResult(); } }
        """);

    [Fact]
    public Task Rop002_no_warning_for_a_domain_value() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C { Result<int> M() => default; }
        """);

    [Fact]
    public Task Rop002_warns_for_a_result_of_Error() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C { {|ROP002:Result<Error>|} M() => default; }
        """);

    [Fact]
    public Task Rop002_warns_for_a_result_of_an_error_subclass() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C { void M() { {|ROP002:Result<NotFoundError>|} r = default; } }
        """);

    [Fact]
    public Task Rop002_warns_for_a_result_of_Ok() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C { void M({|ROP002:Result<Ok<int>>|} r) { } }
        """);

    [Fact]
    public Task Rop002_warns_inside_another_generic() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using System.Collections.Generic;
        using Railway;
        class C { List<{|ROP002:Result<Result<int>>|}> Items = new(); }
        """);

    [Fact]
    public Task Rop001_warns_with_extension_block_syntax() => VerifyAsync<ToResultOnResultAnalyzer>("""
        using Railway;
        class C { void M(NotFoundError e) { var r = {|ROP001:e.ToResult()|}; } }
        """, ExtensionBlockStubs);

    [Fact]
    public Task Rop001_no_warning_with_extension_block_syntax_for_a_result() => VerifyAsync<ToResultOnResultAnalyzer>("""
        using Railway;
        class C { void M(Result<int> r) { var same = r.ToResult(); } }
        """, ExtensionBlockStubs);

    private const string OptionalCaseStubs = Stubs + """
        namespace Railway
        {
            public readonly struct Optional<T> { }
            public sealed record class Set<T>(T Value);
            public sealed record class Unset { }
        }
        """;

    [Fact]
    public Task Rop002_warns_for_an_Optional_of_an_Optional() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C { {|#0:Optional<Optional<int>>|} M() => default; }
        """, OptionalCaseStubs, new DiagnosticResult(ResultOfRailwayTypeAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0).WithArguments("Optional<Optional<int>>", "a Railway type", "its own provided and not-provided states mix with those of the outer Optional"));

    [Fact]
    public Task Rop002_warns_for_an_Optional_of_Set_or_Unset() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C
        {
            {|ROP002:Optional<Set<int>>|} A;
            {|ROP002:Optional<Unset>|} B;
        }
        """, OptionalCaseStubs);

    [Fact]
    public Task Rop002_no_warning_for_an_Optional_of_a_domain_value_or_a_Result() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C
        {
            Optional<int> A;
            Optional<string?> B;
            Result<Optional<int>> C2;
        }
        """, OptionalCaseStubs);

    [Fact]
    public Task Rop002_still_explains_the_Result_case() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C { {|#0:Result<Error>|} M() => default; }
        """, Stubs, new DiagnosticResult(ResultOfRailwayTypeAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0).WithArguments("Result<Error>", "a Railway type", "an Error assigned to it lands on the green track"));

    [Fact]
    public Task Rop002_warns_for_a_result_of_object_or_dynamic() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        #nullable enable
        using Railway;
        class C
        {
            {|ROP002:Result<object>|} A;
            {|ROP002:Result<object?>|} B;
            {|ROP002:Result<dynamic>|} D;
        }
        """);

    [Fact]
    public Task Rop002_explains_the_object_case() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using Railway;
        class C { {|#0:Result<object>|} M() => default; }
        """, Stubs, new DiagnosticResult(ResultOfRailwayTypeAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0).WithArguments("Result<object>", "object", "an Error assigned to it lands on the green track"));

    [Fact]
    public Task Rop002_warns_for_an_interface_Error_implements() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using System;
        using Railway;
        class C { {|ROP002:Result<IEquatable<Error>>|} A; }
        """, """
        namespace Railway
        {
            public class Error : System.IEquatable<Error> { public bool Equals(Error? other) => false; }
            public struct Result<T> { }
        }
        """);

    // An interface Error does not implement, and a type parameter, are left alone.
    [Fact]
    public Task Rop002_no_warning_for_an_interface_or_a_type_parameter() => VerifyAsync<ResultOfRailwayTypeAnalyzer>("""
        using System;
        using Railway;
        class C<T>
        {
            Result<IComparable> A;
            Result<string> B;
            Result<T> D;
        }
        """);

    // Optional<T>.ToResult(error) changes the type (Optional<T> to Result<T>), so it is not a double wrap. The general
    // ToResult() on an Optional gives Result<Optional<T>>, which is not a Railway type in a Result either.
    private const string OptionalStubs = ExtensionBlockStubs + """
        namespace Railway
        {
            public struct Optional<T> { }

            public static class OptionalExtensions
            {
                extension<T>(Optional<T> optional)
                {
                    public Result<T> ToResult(Error errorIfUnset) => default;
                }
            }
        }
        """;

    [Fact]
    public Task Rop001_no_warning_for_ToResult_on_an_Optional() => VerifyAsync<ToResultOnResultAnalyzer>("""
        using Railway;
        class C
        {
            void M(Optional<int> age, Optional<string?> name)
            {
                var required = age.ToResult(new Error());
                var nullable = name.ToResult(new Error());
                var wrapped = age.ToResult();
            }
        }
        """, OptionalStubs);
}
