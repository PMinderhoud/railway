using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Railway.CodeFixes;

namespace Railway.Generators.Tests;

public class RuleAsStepCodeFixTests
{
    private static Task VerifyAsync(string source, string fixedSource)
    {
        var test = new CSharpCodeFixTest<RuleAsStepAnalyzer, RuleAsStepCodeFix, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        foreach (var (state, code) in new[] { (test.TestState, source), (test.FixedState, fixedSource) })
        {
            state.Sources.Add(RuleAsStepAnalyzerTests.Stubs);
            state.Sources.Add(Usings + code);
        }

        return test.RunAsync();
    }

    private const string Usings = """
        using System.Threading.Tasks;
        using Railway;

        """;

    [Fact]
    public Task Negates_the_condition_and_builds_the_error_from_the_value() => VerifyAsync("""
        class C
        {
            Result<Pet> M(Result<Pet> r) =>
                r.Check({|ROP006:pet => pet.IsDeactivated
                    ? new ValidationError("petId", $"{pet.Name} is not active")
                    : Result.Success|});
        }
        """, """
        class C
        {
            Result<Pet> M(Result<Pet> r) =>
                r.Ensure(pet => !pet.IsDeactivated,
                    pet => new ValidationError("petId", $"{pet.Name} is not active"));
        }
        """);

    [Fact]
    public Task Keeps_the_condition_when_the_error_comes_second() => VerifyAsync("""
        class C
        {
            Result<Pet> M(Result<Pet> r) => r.Check({|ROP006:pet => pet.Age > 3 ? Result.Success : new ValidationError("age", "too young")|});
        }
        """, """
        class C
        {
            Result<Pet> M(Result<Pet> r) => r.Ensure(pet => pet.Age > 3, pet => new ValidationError("age", "too young"));
        }
        """);

    [Fact]
    public Task Turns_BindAsync_with_an_awaited_condition_into_EnsureAsync() => VerifyAsync("""
        class C
        {
            static Task<bool> HasAppointmentsAsync(Pet pet) => Task.FromResult(true);
            static Error Busy() => new ValidationError("a", "b");
            Task<Result<Pet>> M(Result<Pet> r) =>
                r.BindAsync({|ROP006:async pet => await HasAppointmentsAsync(pet) ? Busy() : pet.ToResult()|});
        }
        """, """
        class C
        {
            static Task<bool> HasAppointmentsAsync(Pet pet) => Task.FromResult(true);
            static Error Busy() => new ValidationError("a", "b");
            Task<Result<Pet>> M(Result<Pet> r) =>
                r.EnsureAsync(async pet => !await HasAppointmentsAsync(pet), pet => Busy());
        }
        """);

    [Fact]
    public Task Rewrites_an_if_with_returns_and_drops_the_lambda_return_type() => VerifyAsync("""
        class C
        {
            Task<Result<Pet>> M(Task<Result<Pet>> r) =>
                r.Check({|ROP006:pet =>
                {
                    if (pet.IsDeactivated)
                        return new ValidationError("a", "b");
                    return Result.Success;
                }|});

            Result<Pet> N(Result<Pet> r) => r.Bind({|ROP006:Result<Pet> (pet) => pet.Chip == null ? new ValidationError("chip", "missing") : pet|});
        }
        """, """
        class C
        {
            Task<Result<Pet>> M(Task<Result<Pet>> r) =>
                r.Ensure(pet => !pet.IsDeactivated,
                    pet => new ValidationError("a", "b"));

            Result<Pet> N(Result<Pet> r) => r.Ensure(pet => pet.Chip != null, pet => new ValidationError("chip", "missing"));
        }
        """);

    [Fact]
    public Task Keeps_parentheses_the_user_wrote_or_a_typed_parameter_needs() => VerifyAsync("""
        class C
        {
            Result<Pet> M(Result<Pet> r) => r
                .Check({|ROP006:(pet) => pet.IsDeactivated ? new ValidationError("a", "b") : Result.Success|})
                .Bind({|ROP006:Result<Pet> (Pet pet) => pet.Chip == null ? new ValidationError("chip", "missing") : pet|});
        }
        """, """
        class C
        {
            Result<Pet> M(Result<Pet> r) => r
                .Ensure((pet) => !pet.IsDeactivated, (pet) => new ValidationError("a", "b"))
                .Ensure((Pet pet) => pet.Chip != null, (Pet pet) => new ValidationError("chip", "missing"));
        }
        """);

    [Fact]
    public Task Fixes_every_rule_in_one_chain() => VerifyAsync("""
        class C
        {
            Result<Pet> M(Result<Pet> r) => r
                .Check({|ROP006:pet => pet.IsDeactivated ? new ValidationError("pet", "inactive") : Result.Success|})
                .Check({|ROP006:pet => pet.Age < 1 ? new ValidationError("age", "too young") : Result.Success|});
        }
        """, """
        class C
        {
            Result<Pet> M(Result<Pet> r) => r
                .Ensure(pet => !pet.IsDeactivated, pet => new ValidationError("pet", "inactive"))
                .Ensure(pet => pet.Age >= 1, pet => new ValidationError("age", "too young"));
        }
        """);

    [Theory]
    [InlineData("new ValidationError(\"age\", \"too young\")", "pet => new ValidationError(\"age\", \"too young\")")]
    [InlineData("new ValidationError(nameof(Pet.Age), Message + \" years\")", "pet => new ValidationError(nameof(Pet.Age), Message + \" years\")")]
    [InlineData("Inactive", "Inactive")]
    [InlineData("error", "error")]
    [InlineData("new ValidationError(\"age\", TooYoung)", "pet => new ValidationError(\"age\", TooYoung)")]
    [InlineData("new ValidationError(\"age\", $\"{Limit}\")", "pet => new ValidationError(\"age\", $\"{Limit}\")")]
    [InlineData("new ValidationError(\"age\", pet.Name)", "pet => new ValidationError(\"age\", pet.Name)")]
    [InlineData("Make()", "pet => Make()")]
    public Task Passes_an_existing_error_as_it_is_and_builds_a_new_one_only_when_the_rule_fails(string error, string argument) => VerifyAsync($$"""
        class C
        {
            const int Limit = 1;
            const string Message = "at least one";
            static readonly string TooYoung = "too young";
            static readonly Error Inactive = new ValidationError("pet", "inactive");
            static Error Make() => Inactive;
            Result<Pet> M(Result<Pet> r, Error error) => r.Check({|ROP006:pet => pet.Age < Limit ? {{error}} : Result.Success|});
        }
        """, $$"""
        class C
        {
            const int Limit = 1;
            const string Message = "at least one";
            static readonly string TooYoung = "too young";
            static readonly Error Inactive = new ValidationError("pet", "inactive");
            static Error Make() => Inactive;
            Result<Pet> M(Result<Pet> r, Error error) => r.Ensure(pet => pet.Age >= Limit, {{argument}});
        }
        """);

    [Theory]
    [InlineData("pet.Age < 3", "pet.Age >= 3")]
    [InlineData("pet.Age >= 3", "pet.Age < 3")]
    [InlineData("pet.Name == \"Rex\"", "pet.Name != \"Rex\"")]
    [InlineData("!pet.IsDeactivated", "pet.IsDeactivated")]
    [InlineData("!(pet.IsDeactivated && pet.Age > 3)", "pet.IsDeactivated && pet.Age > 3")]
    [InlineData("pet.Name is null", "pet.Name is not null")]
    [InlineData("pet.Name is not { Length: > 3 }", "pet.Name is { Length: > 3 }")]
    [InlineData("pet.IsDeactivated || pet.Age > 3", "!(pet.IsDeactivated || pet.Age > 3)")]
    [InlineData("pet.Weight < 3", "!(pet.Weight < 3)")]         // NaN: not the same as >=
    [InlineData("pet.Chip > 3", "!(pet.Chip > 3)")]             // null: not the same as <=
    [InlineData("pet.Name.StartsWith(\"R\")", "!pet.Name.StartsWith(\"R\")")]
    public Task Negates_as_simply_as_stays_equal(string condition, string rule) => VerifyAsync($$"""
        class C
        {
            Result<Pet> M(Result<Pet> r) => r.Check({|ROP006:pet => {{condition}} ? new ValidationError("a", "b") : Result.Success|});
        }
        """, $$"""
        class C
        {
            Result<Pet> M(Result<Pet> r) => r.Ensure(pet => {{rule}}, pet => new ValidationError("a", "b"));
        }
        """);
}
