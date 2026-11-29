using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Railway.Generators.Tests;

public class GeneratorTests
{
    private static GeneratorDriverRunResult Run(string assemblyName)
    {
        var compilation = CSharpCompilation.Create(assemblyName);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ResultOverloadsGenerator());
        return driver.RunGenerators(compilation).GetRunResult();
    }

    [Fact]
    public void Generates_the_pipeline_and_combine_files_for_the_Railway_assembly()
    {
        var result = Run("Railway");
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, result.GeneratedTrees.Length);
    }

    [Fact]
    public void Generates_nothing_in_other_assemblies()
    {
        var result = Run("MyApp");
        Assert.Empty(result.GeneratedTrees);
    }

    [Theory]
    [InlineData("public static Result<U> Map<U>(this Result source, Func<U> map)")]
    [InlineData("public static Result<U> Map<T1, U>(this Result<T1> source, Func<T1, U> map)")]
    [InlineData("public static Result<U> Map<T1, T2, T3, T4, T5, T6, T7, U>(this Result<(T1, T2, T3, T4, T5, T6, T7)> source, Func<T1, T2, T3, T4, T5, T6, T7, U> map)")]
    [InlineData("public static Result<(T1, T2, U)> Combine<T1, T2, U>(this Result<(T1, T2)> source, Func<T1, T2, Result<U>> combine)")]
    [InlineData("public static async Task<Result<U>> BindAsync<T1, U>(this Task<Result<T1>> source, Func<T1, Task<Result<U>>> bind)")]
    [InlineData("public static Result WithoutValue<T1>(this Result<T1> source)")]
    [InlineData("public static Result<(T1, T2, T3)> Combine<T1, T2, T3>(Result<T1> r1, Result<T2> r2, Result<T3> r3)")]
    [InlineData("public static async Task<Result<(T1, T2)>> CombineAsync<T1, T2>(Task<Result<T1>> t1, Task<Result<T2>> t2)")]
    public void Generates_the_expected_signatures(string signature)
    {
        var text = string.Concat(Run("Railway").GeneratedTrees.Select(t => t.ToString()));
        Assert.Contains(signature, text);
    }

    [Fact]
    public void Stops_Combine_at_seven_values()
    {
        var text = string.Concat(Run("Railway").GeneratedTrees.Select(t => t.ToString()));
        Assert.DoesNotContain("this Result<(T1, T2, T3, T4, T5, T6, T7)> source, Func<T1, T2, T3, T4, T5, T6, T7, Result<U>> combine", text);
    }

    // Only the pipeline file: the combine file uses C# 14 extension blocks, which the Roslyn version
    // the generator builds against cannot parse. The real build compiles both files.
    [Fact]
    public void Generated_pipeline_parses_without_syntax_errors()
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview);
        var tree = Run("Railway").GeneratedTrees.Single(t => t.FilePath.EndsWith("Railway.Pipeline.g.cs"));
        var reparsed = CSharpSyntaxTree.ParseText(tree.ToString(), options);
        Assert.DoesNotContain(reparsed.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
    }
}
