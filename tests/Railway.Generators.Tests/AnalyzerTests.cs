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

    private static Task VerifyAsync(string source)
    {
        var test = new CSharpAnalyzerTest<ToResultOnResultAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(Stubs);
        test.TestState.Sources.Add(source);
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
}
