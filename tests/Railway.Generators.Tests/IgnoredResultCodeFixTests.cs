using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Railway.CodeFixes;

namespace Railway.Generators.Tests;

public class IgnoredResultCodeFixTests
{
    /// <summary>Applies the fix one by one and with fix all; the same source twice means that no fix is offered.</summary>
    private static Task VerifyAsync(string source, string fixedSource)
    {
        var test = new CSharpCodeFixTest<IgnoredResultAnalyzer, IgnoredResultCodeFix, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        foreach (var (state, code) in new[] { (test.TestState, source), (test.FixedState, fixedSource) })
        {
            state.Sources.Add(IgnoredResultAnalyzerTests.Stubs);
            state.Sources.Add(IgnoredResultAnalyzerTests.Service);
            state.Sources.Add(code);
        }

        return test.RunAsync();
    }

    [Fact]
    public Task Discards_calls_awaits_and_null_conditionals() => VerifyAsync("""
        using System.Threading.Tasks;
        class C
        {
            async Task M(Service s)
            {
                // Saves.
                {|ROP003:s.Save();|} // done
                {|ROP003:await s.SaveAsync().ConfigureAwait(false);|}
                {|ROP003:s?.SaveAsync();|}
            }
        }
        """, """
        using System.Threading.Tasks;
        class C
        {
            async Task M(Service s)
            {
                // Saves.
                _ = s.Save(); // done
                _ = await s.SaveAsync().ConfigureAwait(false);
                _ = s?.SaveAsync();
            }
        }
        """);

    [Fact]
    public Task Keeps_the_layout_of_a_chain() => VerifyAsync("""
        using Railway;
        class C
        {
            void M(Service s)
            {
                {|ROP003:s.Find()
                    .Ensure(x => x > 0, new Error())
                    .Tap(x => { });|}
            }
        }
        """, """
        using Railway;
        class C
        {
            void M(Service s)
            {
                _ = s.Find()
                    .Ensure(x => x > 0, new Error())
                    .Tap(x => { });
            }
        }
        """);

    [Fact]
    public Task Discards_in_expression_bodies_lambdas_and_for_loops() => VerifyAsync("""
        using System;
        class C
        {
            void M(Service s) => {|ROP003:s.Save()|};
            void N(Service s)
            {
                Action save = () => {|ROP003:s.Save()|};
                for (var i = 0; i < 3; i++, {|ROP003:s.Save()|}) { }
            }
        }
        """, """
        using System;
        class C
        {
            void M(Service s) => _ = s.Save();
            void N(Service s)
            {
                Action save = () => _ = s.Save();
                for (var i = 0; i < 3; i++, _ = s.Save()) { }
            }
        }
        """);

    [Fact]
    public Task Fixes_a_call_inside_another_ignored_call() => VerifyAsync("""
        using Railway;
        class C
        {
            void M(Service s)
            {
                {|ROP003:s.Find().Tap(x => { {|ROP003:s.Save();|} });|}
            }
        }
        """, """
        using Railway;
        class C
        {
            void M(Service s)
            {
                _ = s.Find().Tap(x => { _ = s.Save(); });
            }
        }
        """);

    [Fact]
    public Task No_fix_where_underscore_is_a_parameter()
    {
        const string source = """
            using System;
            class C
            {
                void M(Service s)
                {
                    Action<int> save = _ => {|ROP003:s.Save()|};
                }
            }
            """;
        return VerifyAsync(source, source);
    }

    [Fact]
    public Task Two_underscore_parameters_are_discards_already() => VerifyAsync("""
        using System;
        class C
        {
            void M(Service s)
            {
                Action<int, int> save = (_, _) => {|ROP003:s.Save()|};
            }
        }
        """, """
        using System;
        class C
        {
            void M(Service s)
            {
                Action<int, int> save = (_, _) => _ = s.Save();
            }
        }
        """);
}
