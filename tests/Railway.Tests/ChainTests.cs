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
