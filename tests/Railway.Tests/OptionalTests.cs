namespace Railway.Tests;

public class OptionalTests
{
    private static readonly Optional<string?> Name = "Ada";
    private static readonly Optional<string?> Cleared = null;
    private static readonly Optional<string?> Missing = default;

    /// <summary>Which case it is, through a switch that has no null arm.</summary>
    private static string Case<T>(Optional<T> optional) => optional switch
    {
        Set<T>(var value) => $"Set({value?.ToString() ?? "null"})",
        Unset => "Unset",
    };

    // ---- The compiler behaviors the type relies on ----

    [Fact]
    public void A_switch_needs_only_the_Set_and_Unset_cases()
    {
        // This file builds with CS8509 and CS8655 as errors (see the project file): a switch with only these two
        // arms is exhaustive, also for null input.
        Assert.Equal(new[] { "Set(Ada)", "Set(null)", "Unset" }, new[] { Case(Name), Case(Cleared), Case(Missing) });
    }

    [Fact]
    public void Default_is_Unset()
    {
        Assert.Equal("Unset", Case(default(Optional<string?>)));
        Assert.Equal("Unset", Case(default(Optional<int?>)));
        Assert.IsType<Unset>(default(Optional<int>).Value);
    }

    [Fact]
    public void Null_for_a_nullable_reference_type_is_Set_null()
    {
        Optional<string?> cleared = null;
        Assert.Equal("Set(null)", Case(cleared));
    }

    [Fact]
    public void Null_for_a_nullable_value_type_is_Set_null()
    {
        Optional<int?> cleared = null;
        Assert.Equal("Set(null)", Case(cleared));
    }

    [Fact]
    public void A_value_converts_and_the_constructors_make_each_case()
    {
        Optional<int> five = 5;
        Assert.Equal("Set(5)", Case(five));
        Assert.Equal("Set(5)", Case(new Optional<int>(new Set<int>(5))));
        Assert.Equal("Unset", Case(new Optional<int>(Unset.Instance)));
        Assert.Throws<ArgumentNullException>(() => new Optional<int>((Set<int>)null!));
    }

    [Fact]
    public void Value_is_never_null_and_HasValue_is_always_true()
    {
        Assert.IsType<Set<string?>>(Cleared.Value);
        Assert.Same(Unset.Instance, Missing.Value);
        Assert.True(Missing.HasValue);
    }

    // ---- Inspect ----

    [Fact]
    public void IsSet_and_IsUnset()
    {
        Assert.Equal(new[] { true, true, false }, new[] { Name.IsSet, Cleared.IsSet, Missing.IsSet });
        Assert.Equal(new[] { false, false, true }, new[] { Name.IsUnset, Cleared.IsUnset, Missing.IsUnset });
    }

    [Fact]
    public void TryGetValue_with_out_var()
    {
        Assert.True(Name.TryGetValue(out var name));
        Assert.Equal("Ada", name);

        Assert.True(Cleared.TryGetValue(out var cleared));
        Assert.Null(cleared);

        Assert.False(Missing.TryGetValue(out var missing));
        Assert.Null(missing);
    }

    // ---- Read ----

    [Fact]
    public void ValueOr_keeps_the_current_value_only_when_nothing_was_provided()
    {
        Assert.Equal(new[] { "Ada", null, "current" }, new[] { Name.ValueOr("current"), Cleared.ValueOr("current"), Missing.ValueOr("current") });
    }

    [Fact]
    public void ValueOr_with_a_function_calls_it_only_when_nothing_was_provided()
    {
        int calls = 0;
        string? Current() { calls++; return "current"; }

        Assert.Equal(new[] { "Ada", null, "current" }, new[] { Name.ValueOr(Current), Cleared.ValueOr(Current), Missing.ValueOr(Current) });
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ValueOrDefault_gives_the_value_or_the_default()
    {
        Assert.Equal(new[] { "Ada", null, null }, new[] { Name.ValueOrDefault(), Cleared.ValueOrDefault(), Missing.ValueOrDefault() });

        Optional<int> five = 5;
        Assert.Equal(new[] { 5, 0 }, new[] { five.ValueOrDefault(), default(Optional<int>).ValueOrDefault() });

        Optional<int?> cleared = null;
        Assert.Equal(new int?[] { null, null }, new[] { cleared.ValueOrDefault(), default(Optional<int?>).ValueOrDefault() });
    }

    [Fact]
    public void Match_picks_the_case()
    {
        static string Describe(Optional<string?> o) => o.Match(value => $"set {value ?? "null"}", () => "unset");
        Assert.Equal(new[] { "set Ada", "set null", "unset" }, new[] { Describe(Name), Describe(Cleared), Describe(Missing) });
    }

    // ---- Side effect and transform ----

    [Fact]
    public void Tap_runs_only_when_set_and_returns_the_source()
    {
        var seen = new List<string?>();
        Assert.Equal("Set(Ada)", Case(Name.Tap(seen.Add)));
        Assert.Equal("Set(null)", Case(Cleared.Tap(seen.Add)));
        Assert.Equal("Unset", Case(Missing.Tap(seen.Add)));
        Assert.Equal(new[] { "Ada", null }, seen.ToArray());
    }

    [Fact]
    public void Map_changes_a_set_value_and_also_gets_null()
    {
        static Optional<int> Length(Optional<string?> o) => o.Map(s => s?.Length ?? -1);
        Assert.Equal(new[] { "Set(3)", "Set(-1)", "Unset" }, new[] { Case(Length(Name)), Case(Length(Cleared)), Case(Length(Missing)) });
    }

    // ---- Bridge to Result ----

    private static Result<int> ParseAge(string? text) =>
        int.TryParse(text, out var age) ? age : new ValidationError("age", "Not a number");

    private static string Outcome<T>(Result<Optional<T>> result) => result.Match(Case, error => $"error {error.Code}");

    [Fact]
    public void Validate_runs_only_when_set_and_turns_the_value()
    {
        Optional<string?> valid = "42";
        Assert.Equal("Set(42)", Outcome(valid.Validate(ParseAge)));
        Assert.Equal("error validation", Outcome(Name.Validate(ParseAge)));
        Assert.Equal("error validation", Outcome(Cleared.Validate(ParseAge)));
        Assert.Equal("Unset", Outcome(Missing.Validate(ParseAge)));
    }

    [Fact]
    public void Validate_with_a_rule_keeps_the_optional()
    {
        static Result NotTooLong(string? text) =>
            text is { Length: > 5 } ? new ValidationError("name", "Too long") : Result.Success;
        Optional<string?> tooLong = "Ada Lovelace";

        Assert.Equal("Set(Ada)", Outcome(Name.Validate(NotTooLong)));
        Assert.Equal("Set(null)", Outcome(Cleared.Validate(NotTooLong)));
        Assert.Equal("Unset", Outcome(Missing.Validate(NotTooLong)));
        Assert.Equal("error validation", Outcome(tooLong.Validate(NotTooLong)));
    }

    [Fact]
    public async Task ValidateAsync_awaits_only_when_set()
    {
        int calls = 0;
        async Task<Result<int>> ParseLater(string? text)
        {
            calls++;
            await Task.Yield();
            return ParseAge(text);
        }

        Optional<string?> valid = "7";
        Assert.Equal("Set(7)", Outcome(await valid.ValidateAsync(ParseLater)));
        Assert.Equal("error validation", Outcome(await Cleared.ValidateAsync(ParseLater)));
        Assert.Equal("Unset", Outcome(await Missing.ValidateAsync(ParseLater)));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ValidateAsync_with_a_rule_keeps_the_optional_and_awaits_only_when_set()
    {
        int calls = 0;
        async Task<Result> NotTaken(string? email)
        {
            calls++;
            await Task.Yield();
            return email == "taken@example.com" ? new ConflictError("Email is taken") : Result.Success;
        }

        Optional<string?> taken = "taken@example.com";
        Assert.Equal("Set(Ada)", Outcome(await Name.ValidateAsync(NotTaken)));
        Assert.Equal("Set(null)", Outcome(await Cleared.ValidateAsync(NotTaken)));
        Assert.Equal("Unset", Outcome(await Missing.ValidateAsync(NotTaken)));
        Assert.Equal("error conflict", Outcome(await taken.ValidateAsync(NotTaken)));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task An_async_lambda_picks_the_rule_or_the_conversion_by_what_it_returns()
    {
        Result<Optional<string?>> rule = await Name.ValidateAsync(async text => { await Task.Yield(); return Result.Success; });
        Result<Optional<int>> conversion = await Name.ValidateAsync(async text => { await Task.Yield(); return (Result<int>)text!.Length; });

        Assert.Equal("Set(Ada)", Outcome(rule));
        Assert.Equal("Set(3)", Outcome(conversion));
    }

    [Fact]
    public async Task EnsureAsync_checks_only_when_set()
    {
        var error = new ValidationError("name", "Too short");
        int calls = 0;
        async Task<bool> LongEnough(string? s)
        {
            calls++;
            await Task.Yield();
            return s is { Length: >= 3 };
        }

        Optional<string?> tooShort = "Al";
        Assert.Equal("Set(Ada)", Outcome(await Name.EnsureAsync(LongEnough, error)));
        Assert.Equal("error validation", Outcome(await Cleared.EnsureAsync(LongEnough, error)));
        Assert.Equal("Unset", Outcome(await Missing.EnsureAsync(LongEnough, error)));
        Assert.Equal("error validation", Outcome(await tooShort.EnsureAsync(LongEnough, error)));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task ValidateAsync_with_a_null_error_does_NotNull_then_the_async_check()
    {
        var nullError = new ValidationError("age", "Cannot be cleared");
        int calls = 0;
        async Task<Result<int>> Parse(string text)
        {
            calls++;
            await Task.Yield();
            return ParseAge(text);
        }

        Optional<string?> valid = "42";
        Assert.Equal("Set(42)", Outcome(await valid.ValidateAsync(Parse, nullError)));
        Assert.Same(nullError, R.Error(await Cleared.ValidateAsync(Parse, nullError)));
        Assert.Equal("Unset", Outcome(await Missing.ValidateAsync(Parse, nullError)));
        Assert.Equal("error validation", Outcome(await Name.ValidateAsync(Parse, nullError)));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ValidateAsync_with_a_null_error_for_a_value_type()
    {
        var nullError = new ValidationError("age", "Cannot be cleared");
        static async Task<Result<int>> Adult(int age)
        {
            await Task.Yield();
            return age >= 18 ? age : new ValidationError("age", "Too young");
        }

        Optional<int?> adult = 30;
        Optional<int?> child = 12;
        Optional<int?> cleared = null;

        Assert.Equal("Set(30)", Outcome(await adult.ValidateAsync(Adult, nullError)));
        Assert.Equal("error validation", Outcome(await child.ValidateAsync(Adult, nullError)));
        Assert.Equal("Unset", Outcome(await default(Optional<int?>).ValidateAsync(Adult, nullError)));
        Assert.Same(nullError, R.Error(await cleared.ValidateAsync(Adult, nullError)));
    }

    [Fact]
    public void Ensure_checks_only_when_set()
    {
        var error = new ValidationError("name", "Too short");
        static bool LongEnough(string? s) => s is { Length: >= 3 };
        Optional<string?> tooShort = "Al";

        Assert.Equal("Set(Ada)", Outcome(Name.Ensure(LongEnough, error)));
        Assert.Equal("error validation", Outcome(Cleared.Ensure(LongEnough, error)));
        Assert.Equal("Unset", Outcome(Missing.Ensure(LongEnough, error)));
        Assert.Equal("error validation", Outcome(tooShort.Ensure(LongEnough, error)));
    }

    [Fact]
    public void ToResult_makes_a_field_required()
    {
        var required = new ValidationError("name", "Required");

        Assert.Equal("Ada", R.Value(Name.ToResult(required)));
        Assert.Null(R.Value(Cleared.ToResult(required)));
        Assert.Same(required, R.Error(Missing.ToResult(required)));
    }

    // ---- Null safety ----

    [Fact]
    public void NotNull_refuses_a_provided_null_for_a_reference_type()
    {
        var error = new ValidationError("name", "Cannot be cleared");

        Result<Optional<string>> set = Name.NotNull(error);
        Assert.Equal(new[] { "Set(Ada)", "error validation", "Unset" },
            new[] { Outcome(set), Outcome(Cleared.NotNull(error)), Outcome(Missing.NotNull(error)) });
    }

    [Fact]
    public void NotNull_refuses_a_provided_null_for_a_value_type()
    {
        var error = new ValidationError("age", "Cannot be cleared");
        Optional<int?> age = 30;
        Optional<int?> cleared = null;
        Optional<int?> missing = default;

        Result<Optional<int>> set = age.NotNull(error);
        Assert.Equal(new[] { "Set(30)", "error validation", "Unset" },
            new[] { Outcome(set), Outcome(cleared.NotNull(error)), Outcome(missing.NotNull(error)) });
    }

    [Fact]
    public void Validate_with_a_null_error_does_NotNull_then_Validate()
    {
        var nullError = new ValidationError("age", "Cannot be cleared");
        int calls = 0;
        Result<int> Parse(string text)
        {
            calls++;
            return ParseAge(text);
        }

        Optional<string?> valid = "42";
        Assert.Equal("Set(42)", Outcome(valid.Validate(Parse, nullError)));
        Assert.Same(nullError, R.Error(Cleared.Validate(Parse, nullError)));
        Assert.Equal("Unset", Outcome(Missing.Validate(Parse, nullError)));
        Assert.Equal("error validation", Outcome(Name.Validate(Parse, nullError)));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Validate_with_a_null_error_for_a_value_type()
    {
        var nullError = new ValidationError("age", "Cannot be cleared");
        static Result<int> Adult(int age) => age >= 18 ? age : new ValidationError("age", "Too young");
        Optional<int?> adult = 30;
        Optional<int?> child = 12;
        Optional<int?> cleared = null;

        Assert.Equal(new[] { "Set(30)", "error validation", "Unset" },
            new[] { Outcome(adult.Validate(Adult, nullError)), Outcome(child.Validate(Adult, nullError)), Outcome(default(Optional<int?>).Validate(Adult, nullError)) });
        Assert.Same(nullError, R.Error(cleared.Validate(Adult, nullError)));
    }
}
