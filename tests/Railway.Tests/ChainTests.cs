namespace Railway.Tests;

public class ChainTests
{
    private static readonly Error Boom = new("boom", "It broke");

    [Fact]
    public void Map_changes_the_value_on_the_green_track()
    {
        var result = R.Ok(2).Map(x => x * 10);
        Assert.Equal(20, R.Value(result));
    }

    [Fact]
    public void Map_keeps_the_error_on_the_red_track()
    {
        bool called = false;
        var result = R.Fail<int>(Boom).Map(x => { called = true; return x; });
        Assert.Same(Boom, R.Error(result));
        Assert.False(called);
    }

    [Fact]
    public void Bind_stops_at_the_first_error()
    {
        int calls = 0;
        var result = R.Ok(1)
            .Bind(_ => { calls++; return R.Fail<int>(Boom); })
            .Bind(x => { calls++; return R.Ok(x); });

        Assert.Same(Boom, R.Error(result));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Ensure_goes_to_red_with_the_given_error()
    {
        var error = new BusinessRuleError("too.small");
        var result = R.Ok(3).Ensure(x => x > 5, error);
        Assert.Same(error, R.Error(result));
    }

    [Fact]
    public void Ensure_keeps_the_value_when_the_rule_holds()
    {
        var result = R.Ok(8).Ensure(x => x > 5, Boom);
        Assert.Equal(8, R.Value(result));
    }

    [Fact]
    public void Ensure_builds_the_error_from_the_value()
    {
        var result = R.Ok(3).Ensure(x => x > 5, x => new BusinessRuleError("too.small", $"{x} is too small"));
        var error = Assert.IsType<BusinessRuleError>(R.Error(result));
        Assert.Equal("3 is too small", error.Message);
    }

    [Fact]
    public void Ensure_builds_the_error_only_when_the_rule_fails()
    {
        int built = 0;
        R.Ok(8).Ensure(x => x > 5, _ => { built++; return Boom; });
        R.Fail<int>(Boom).Ensure(x => x > 5, _ => { built++; return Boom; });
        Assert.Equal(0, built);
    }

    [Fact]
    public void TapError_runs_only_on_failure_and_keeps_the_result()
    {
        var seen = new List<Error>();
        var ok = R.Ok(1).TapError(seen.Add);
        var failed = R.Fail<int>(Boom).TapError(seen.Add);

        Assert.Equal(1, R.Value(ok));
        Assert.Same(Boom, R.Error(failed));
        Assert.Equal(new[] { Boom }, seen);
    }

    [Fact]
    public void Switch_runs_the_action_for_the_track()
    {
        var seen = new List<string>();
        R.Ok(1).Switch(x => seen.Add($"ok {x}"), e => seen.Add($"error {e.Code}"));
        R.Fail<int>(Boom).Switch(x => seen.Add($"ok {x}"), e => seen.Add($"error {e.Code}"));
        Assert.Equal(new[] { "ok 1", "error boom" }, seen);
    }

    [Fact]
    public void Recover_gets_back_to_the_green_track_with_a_plain_value()
    {
        var result = R.Fail<int>(Boom).Recover(e => 42);
        Assert.Equal(42, R.Value(result));
    }

    [Fact]
    public void Recover_can_return_another_error()
    {
        var other = new ConflictError();
        var result = R.Fail<int>(Boom).Recover(e => other);
        Assert.Same(other, R.Error(result));
    }

    [Fact]
    public void Recover_leaves_a_success_alone()
    {
        bool called = false;
        var result = R.Ok(1).Recover(e => { called = true; return 2; });
        Assert.Equal(1, R.Value(result));
        Assert.False(called);
    }

    [Fact]
    public void Recover_with_an_error_type_recovers_only_from_that_type()
    {
        var notFound = R.Fail<string>(new NotFoundError("User", 7))
            .Recover((NotFoundError e) => $"no {e.Resource} {e.Id}");
        Assert.Equal("no User 7", R.Value(notFound));

        var other = R.Fail<string>(Boom).Recover((NotFoundError e) => "fallback");
        Assert.Same(Boom, R.Error(other));
    }

    [Fact]
    public void Recover_with_an_error_type_matches_derived_errors()
    {
        var result = R.Fail<int>(new TestNotFound()).Recover((NotFoundError e) => 0);
        Assert.Equal(0, R.Value(result));
    }

    private sealed record class TestNotFound() : NotFoundError("Thing", 1);

    [Fact]
    public void MapError_with_an_error_type_changes_only_that_type()
    {
        var conflict = new ConflictError();
        var mapped = R.Fail<int>(new TestNotFound()).MapError((NotFoundError e) => conflict);
        Assert.Same(conflict, R.Error(mapped));

        var untouched = R.Fail<int>(Boom).MapError((NotFoundError e) => conflict);
        Assert.Same(Boom, R.Error(untouched));

        var ok = R.Ok(1).MapError((NotFoundError e) => conflict);
        Assert.Equal(1, R.Value(ok));
    }

    [Fact]
    public void TapError_with_an_error_type_runs_only_for_that_type()
    {
        var seen = new List<string>();
        R.Fail<int>(new TestNotFound()).TapError((NotFoundError e) => seen.Add(e.Resource));
        R.Fail<int>(Boom).TapError((NotFoundError e) => seen.Add("wrong"));
        R.Ok(1).TapError((NotFoundError e) => seen.Add("wrong"));

        Assert.Equal(new[] { "Thing" }, seen);
    }

    [Fact]
    public void Typed_MapError_and_TapError_on_a_result_without_a_value()
    {
        var seen = new List<string>();
        var result = R.Fail(new ConflictError())
            .TapError((ConflictError e) => seen.Add(e.Code))
            .MapError((ConflictError e) => new BusinessRuleError("stale"));

        Assert.IsType<BusinessRuleError>(R.Error(result));
        Assert.Equal(new[] { "conflict" }, seen);
    }

    [Fact]
    public void ValueOr_gives_the_value_or_the_fallback()
    {
        Assert.Equal(1, R.Ok(1).ValueOr(0));
        Assert.Equal(0, R.Fail<int>(Boom).ValueOr(0));
    }

    [Fact]
    public void ValueOr_builds_the_fallback_from_the_error_only_when_needed()
    {
        int built = 0;
        Assert.Equal("boom", R.Fail<string>(Boom).ValueOr(e => { built++; return e.Code; }));
        Assert.Equal("ok", R.Ok("ok").ValueOr(e => { built++; return e.Code; }));
        Assert.Equal(1, built);
    }

    [Fact]
    public void ValueOr_on_a_tuple_result()
    {
        var pair = R.Ok("Ada").Combine(name => R.Fail<int>(Boom)).ValueOr(("none", 0));
        Assert.Equal(("none", 0), pair);
    }

    [Fact]
    public void Tap_runs_only_on_success()
    {
        var seen = new List<int>();
        R.Ok(1).Tap(seen.Add);
        R.Fail<int>(Boom).Tap(seen.Add);
        Assert.Equal(new[] { 1 }, seen);
    }

    [Fact]
    public void Match_picks_the_track()
    {
        Assert.Equal("ok 1", R.Ok(1).Match(x => $"ok {x}", e => e.Code));
        Assert.Equal("boom", R.Fail<int>(Boom).Match(x => $"ok {x}", e => e.Code));
    }

    [Fact]
    public void MapError_changes_only_the_error()
    {
        var result = R.Fail<int>(Boom).MapError(_ => new UnavailableError());
        Assert.IsType<UnavailableError>(R.Error(result));
        Assert.Equal(4, R.Value(R.Ok(4).MapError(_ => Boom)));
    }

    [Fact]
    public void A_default_result_throws_instead_of_pretending_to_succeed()
    {
        Result<int> empty = default;
        Assert.Throws<InvalidOperationException>(() => empty.Map(x => x));
    }

    [Fact]
    public void A_switch_on_the_union_handles_both_cases()
    {
        Result<int> result = R.Ok(5);
        string text = result switch
        {
            Ok<int> ok => $"value {ok.Value}",
            Error error => error.Message,
            null => "empty",
        };
        Assert.Equal("value 5", text);
    }

    [Fact]
    public void Query_syntax_chains_binds_and_keeps_earlier_values()
    {
        var result =
            from a in R.Ok(2)
            from b in R.Ok(3)
            from c in R.Ok(a * b)
            select a + b + c;

        Assert.Equal(11, R.Value(result));
    }

    [Fact]
    public void Query_syntax_stops_at_the_first_error()
    {
        var result =
            from a in R.Ok(2)
            from b in R.Fail<int>(Boom)
            select a + b;

        Assert.Same(Boom, R.Error(result));
    }

    [Fact]
    public void IsOk_and_IsError_tell_the_track()
    {
        Assert.True(R.Ok(1).IsOk);
        Assert.False(R.Ok(1).IsError);
        Assert.True(R.Fail<int>(Boom).IsError);
        Assert.True(Result.Success.IsOk);
        Assert.True(R.Fail(Boom).IsError);
    }
}
