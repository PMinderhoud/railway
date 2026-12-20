using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace Railway.Generators.Tests;

public class IgnoredResultAnalyzerTests
{
    // Stand-ins for the Railway types and a few chain methods, in C# 14 extension blocks as the library has them.
    internal const string Stubs = """
        using System;
        using System.Threading.Tasks;

        namespace Railway
        {
            public class Error { }
            public struct Result<T> { }
            public struct Result { public static Result Success => default; }

            public static class Pipeline
            {
                extension<T>(Result<T> source)
                {
                    public Result<T> Tap(Action<T> tap) => source;
                    public Result<T> TapError(Action<Error> tap) => source;
                    public Result<T> Ensure(Func<T, bool> predicate, Error error) => source;
                    public void Switch(Action<T> onOk, Action<Error> onError) { }
                }

                extension<T>(Task<Result<T>> source)
                {
                    public Task<Result<T>> Tap(Action<T> tap) => source;
                }
            }
        }
        """;

    private static Task VerifyAsync(string source)
    {
        var test = new CSharpAnalyzerTest<IgnoredResultAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(Stubs);
        test.TestState.Sources.Add(source);
        return test.RunAsync();
    }

    internal const string Service = """
        using System.Threading.Tasks;
        using Railway;

        class Service
        {
            public Result Save() => Result.Success;
            public Result<int> Find() => default;
            public Task<Result> SaveAsync() => Task.FromResult(Result.Success);
            public Task<Result<int>> FindAsync() => Task.FromResult(default(Result<int>));
            public ValueTask<Result> SaveValueAsync() => default;
            public int Count() => 0;
            public Task LogAsync() => Task.CompletedTask;
        }
        """;

    [Fact]
    public Task Warns_for_an_ignored_Result() => VerifyAsync(Service + """
        class C { void M(Service s) { {|ROP003:s.Save();|} } }
        """);

    [Fact]
    public Task Warns_for_an_ignored_Result_with_a_value() => VerifyAsync(Service + """
        class C { void M(Service s) { {|ROP003:s.Find();|} } }
        """);

    [Fact]
    public Task Warns_for_an_awaited_Result_that_is_ignored() => VerifyAsync(Service + """
        class C { async Task M(Service s) { {|ROP003:await s.SaveAsync();|} {|ROP003:await s.FindAsync();|} } }
        """);

    [Fact]
    public Task Warns_for_a_task_of_a_Result_that_is_neither_awaited_nor_used() => VerifyAsync(Service + """
        class C { void M(Service s) { {|ROP003:s.SaveAsync();|} {|ROP003:s.SaveValueAsync();|} } }
        """);

    [Fact]
    public Task Warns_for_a_chain_that_ends_on_a_step_that_can_fail() => VerifyAsync(Service + """
        class C { void M(Service s, Result<int> r) { {|ROP003:r.Ensure(x => x > 0, new Error());|} } }
        """);

    [Fact]
    public Task Warns_for_Tap_on_a_call_because_that_result_is_lost() => VerifyAsync(Service + """
        class C { void M(Service s) { {|ROP003:s.Find().Tap(x => { });|} } }
        """);

    [Fact]
    public Task No_warning_for_a_discard() => VerifyAsync(Service + """
        class C { async Task M(Service s) { _ = s.Save(); _ = await s.FindAsync(); _ = s.SaveAsync(); } }
        """);

    [Fact]
    public Task No_warning_when_the_result_is_used() => VerifyAsync(Service + """
        class C
        {
            Result M(Service s)
            {
                var found = s.Find();
                if (found.Equals(default(Result<int>))) { }
                return s.Save();
            }
        }
        """);

    [Fact]
    public Task No_warning_for_Tap_or_TapError_on_a_variable_because_it_still_holds_the_result() => VerifyAsync(Service + """
        class C
        {
            Result<int> field;
            async Task M(Result<int> parameter, Task<Result<int>> pending)
            {
                var local = parameter;
                local.Tap(x => { });
                parameter.TapError(e => { }).Tap(x => { });
                field.Tap(x => { });
                await pending.Tap(x => { });
            }
        }
        """);

    [Fact]
    public Task No_warning_for_methods_that_return_something_else() => VerifyAsync(Service + """
        class C { async Task M(Service s, Result<int> r) { s.Count(); await s.LogAsync(); r.Switch(x => { }, e => { }); } }
        """);

    [Fact]
    public Task Warns_behind_a_null_conditional() => VerifyAsync(Service + """
        class C { async Task M(Service s) { {|ROP003:s?.Save();|} {|ROP003:s?.SaveAsync();|} {|ROP003:await s?.FindAsync();|} } }
        """);

    [Fact]
    public Task Warns_for_an_awaited_variable() => VerifyAsync(Service + """
        class C
        {
            Task<Result> field;
            async Task M(Service s, Task<Result<int>> parameter)
            {
                var local = s.SaveAsync();
                {|ROP003:await local;|}
                {|ROP003:await parameter;|}
                {|ROP003:await field.ConfigureAwait(false);|}
            }
        }
        """);

    [Fact]
    public Task Looks_through_ConfigureAwait_and_names_the_real_method()
    {
        var test = new CSharpAnalyzerTest<IgnoredResultAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(Stubs);
        test.TestState.Sources.Add(Service + """
            class C { async Task M(Service s) { {|#0:await s.SaveAsync().ConfigureAwait(false);|} } }
            """);
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(IgnoredResultAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                .WithLocation(0).WithArguments("Result", "SaveAsync"));
        return test.RunAsync();
    }

    [Fact]
    public Task No_warning_for_Tap_on_a_variable_with_ConfigureAwait() => VerifyAsync(Service + """
        class C { async Task M(Task<Result<int>> pending) { await pending.Tap(x => { }).ConfigureAwait(false); } }
        """);
}
