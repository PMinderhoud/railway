using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace Railway.Generators.Tests;

public class RuleAsStepAnalyzerTests
{
    // Stand-ins for the Railway types and the pipeline methods, in extension blocks as the library has them. The library's
    // Result is a union; here the conversions are plain implicit operators, which the analyzer looks through the same way.
    internal const string Stubs = """
        using System;
        using System.Threading.Tasks;

        namespace Railway
        {
            public class Error { }
            public class ValidationError : Error { public ValidationError(string field, string message) { } }
            public sealed class Ok<T> { public Ok(T value) => Value = value; public T Value { get; } }

            public readonly struct Result
            {
                public static Result Success => default;
                public static implicit operator Result(Error error) => default;
            }

            public readonly struct Result<T>
            {
                public static implicit operator Result<T>(T value) => default;
                public static implicit operator Result<T>(Error error) => default;
                public static implicit operator Result<T>(Ok<T> ok) => default;
            }

            public static class ToResultExtensions
            {
                public static Result<T> ToResult<T>(this T value) => value;
            }

            public static class ResultPipelineExtensions
            {
                extension<T>(Result<T> source)
                {
                    public Result<T> Check(Func<T, Result> check) => source;
                    public Task<Result<T>> CheckAsync(Func<T, Task<Result>> check) => Task.FromResult(source);
                    public Result<U> Bind<U>(Func<T, Result<U>> bind) => default;
                    public Result Bind(Func<T, Result> bind) => default;
                    public Task<Result<U>> BindAsync<U>(Func<T, Task<Result<U>>> bind) => Task.FromResult(default(Result<U>));
                    public Result<T> Ensure(Func<T, bool> predicate, Error error) => source;
                    public Result<T> Ensure(Func<T, bool> predicate, Func<T, Error> error) => source;
                    public Task<Result<T>> EnsureAsync(Func<T, Task<bool>> predicate, Error error) => Task.FromResult(source);
                    public Task<Result<T>> EnsureAsync(Func<T, Task<bool>> predicate, Func<T, Error> error) => Task.FromResult(source);
                }

                extension<T>(Task<Result<T>> source)
                {
                    public Task<Result<T>> Check(Func<T, Result> check) => source;
                    public Task<Result<T>> Ensure(Func<T, bool> predicate, Error error) => source;
                    public Task<Result<T>> Ensure(Func<T, bool> predicate, Func<T, Error> error) => source;
                }

                extension(Result source)
                {
                    public Result Bind(Func<Result> bind) => source;
                    public Result Ensure(Func<bool> predicate, Error error) => source;
                }
            }
        }

        public sealed record Pet(string Name, bool IsDeactivated, int Age, double Weight, int? Chip);
        """;

    private static Task VerifyAsync(string source)
    {
        var test = new CSharpAnalyzerTest<RuleAsStepAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(Stubs);
        test.TestState.Sources.Add(source);
        return test.RunAsync();
    }

    [Fact]
    public Task Reports_a_rule_in_Check_either_way_round() => VerifyAsync("""
        using Railway;
        class C
        {
            void M(Result<Pet> r)
            {
                r.Check({|ROP006:pet => pet.IsDeactivated ? new ValidationError("pet", "inactive") : Result.Success|});
                r.Check({|ROP006:pet => pet.Age > 3 ? Result.Success : new ValidationError("age", "too young")|});
            }
        }
        """);

    [Fact]
    public Task Reports_Bind_that_keeps_the_value() => VerifyAsync("""
        using Railway;
        class C
        {
            void M(Result<Pet> r, Result plain)
            {
                r.Bind({|ROP006:pet => pet.IsDeactivated ? new ValidationError("a", "b") : pet.ToResult()|});
                r.Bind({|ROP006:Result<Pet> (pet) => pet.IsDeactivated ? new ValidationError("a", "b") : new Ok<Pet>(pet)|});
                r.Bind({|ROP006:Result<Pet> (pet) => pet.IsDeactivated ? new ValidationError("a", "b") : pet|});
                plain.Bind({|ROP006:() => System.DateTime.Now.Year > 3000 ? new ValidationError("a", "b") : Result.Success|});
            }
        }
        """);

    [Fact]
    public Task Reports_an_if_with_returns() => VerifyAsync("""
        using System.Threading.Tasks;
        using Railway;
        class C
        {
            void M(Task<Result<Pet>> r)
            {
                r.Check({|ROP006:pet => { if (pet.IsDeactivated) return new ValidationError("a", "b"); return Result.Success; }|});
                r.Check({|ROP006:pet => { if (pet.IsDeactivated) { return new ValidationError("a", "b"); } else { return Result.Success; } }|});
                r.Check({|ROP006:pet => { return pet.IsDeactivated ? new ValidationError("a", "b") : Result.Success; }|});
            }
        }
        """);

    [Fact]
    public Task Reports_an_awaited_condition_for_EnsureAsync()
    {
        var test = new CSharpAnalyzerTest<RuleAsStepAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(Stubs);
        test.TestState.Sources.Add("""
            using System.Threading.Tasks;
            using Railway;
            class C
            {
                static Task<bool> InUseAsync(Pet pet) => Task.FromResult(true);
                void M(Result<Pet> r)
                {
                    r.CheckAsync({|#0:async pet => await InUseAsync(pet) ? new ValidationError("a", "b") : Result.Success|});
                    r.BindAsync({|#1:async pet => await InUseAsync(pet) ? new ValidationError("a", "b") : pet.ToResult()|});
                }
            }
            """);
        test.ExpectedDiagnostics.Add(Diagnostic(0, "EnsureAsync"));
        test.ExpectedDiagnostics.Add(Diagnostic(1, "EnsureAsync"));
        return test.RunAsync();
    }

    [Fact]
    public Task No_report_for_a_real_step_or_another_value() => VerifyAsync("""
        using System.Threading.Tasks;
        using Railway;
        class C
        {
            static Result Save(Pet pet) => Result.Success;
            static Task<Result> SaveAsync(Pet pet) => Task.FromResult(Result.Success);
            void M(Result<Pet> r)
            {
                r.Check(pet => pet.IsDeactivated ? Save(pet) : Result.Success);
                r.CheckAsync(async pet => pet.IsDeactivated ? await SaveAsync(pet) : Result.Success);
                r.Bind(pet => pet.IsDeactivated ? new ValidationError("a", "b") : (pet with { Age = 1 }).ToResult());
                r.Bind(pet => pet.IsDeactivated ? new ValidationError("a", "b") : Result.Success);   // drops the value
                r.Check(pet => pet.IsDeactivated ? new ValidationError("a", "b") : Save(pet));
                r.Check(Save);
            }
        }
        """);

    [Fact]
    public Task No_report_outside_a_chain_or_for_an_async_lambda_without_await_in_the_condition() => VerifyAsync("""
        using System;
        using System.Threading.Tasks;
        using Railway;
        class C
        {
            static Result Validate(Pet pet) => pet.IsDeactivated ? new ValidationError("a", "b") : Result.Success;
            void M(Result<Pet> r)
            {
                Func<Pet, Result> rule = pet => pet.IsDeactivated ? new ValidationError("a", "b") : Result.Success;
            #pragma warning disable CS1998
                r.CheckAsync(async pet => pet.IsDeactivated ? new ValidationError("a", "b") : Result.Success);
            #pragma warning restore CS1998
            }
        }
        """);

    [Fact]
    public Task No_report_when_the_error_uses_a_variable_the_condition_declares() => VerifyAsync("""
        using Railway;
        class C
        {
            void M(Result<Pet> r)
            {
                r.Check(pet => pet.Name is var name && name.Length > 30 ? new ValidationError("name", name) : Result.Success);
                r.Check({|ROP006:pet => pet.Name is var name && name.Length > 30 ? new ValidationError("name", "too long") : Result.Success|});
            }
        }
        """);

    internal static DiagnosticResult Diagnostic(int location, string method) =>
        new DiagnosticResult(RuleAsStepAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(location).WithArguments(method)
            .WithOptions(DiagnosticOptions.IgnoreAdditionalLocations);
}
