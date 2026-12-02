namespace Railway.Tests;

public class CheckTests
{
    private static readonly Error Boom = new("boom", "It broke");

    [Fact]
    public void Check_keeps_the_value_when_the_step_succeeds()
    {
        var steps = new List<int>();
        var result = R.Ok(5).Check(x => { steps.Add(x); return Result.Success; });

        Assert.Equal(5, R.Value(result));
        Assert.Equal(new[] { 5 }, steps);
    }

    [Fact]
    public void Check_switches_to_the_red_track_with_the_steps_error()
    {
        var conflict = new ConflictError();
        var result = R.Ok(5).Check(x => R.Fail(conflict));

        Assert.Same(conflict, R.Error(result));
    }

    [Fact]
    public void Check_does_not_run_on_the_red_track()
    {
        bool ran = false;
        var result = R.Fail<int>(Boom).Check(x => { ran = true; return Result.Success; });

        Assert.Same(Boom, R.Error(result));
        Assert.False(ran);
    }

    [Fact]
    public void Check_ignores_the_value_of_a_step_with_a_value()
    {
        var kept = R.Ok("order").Check(s => R.Ok(s.Length));
        Assert.Equal("order", R.Value(kept));

        var notFound = new NotFoundError("Stock", 1);
        var failed = R.Ok("order").Check(s => R.Fail<int>(notFound));
        Assert.Same(notFound, R.Error(failed));
    }

    [Fact]
    public void Check_can_return_an_error_directly()
    {
        var result = R.Ok(5).Check(x => x > 3 ? new BusinessRuleError("too.big") : Result.Success);
        Assert.IsType<BusinessRuleError>(R.Error(result));
    }

    [Fact]
    public void Check_stops_the_chain_at_the_first_failing_step()
    {
        var steps = new List<string>();
        var result = R.Ok(1)
            .Check(x => { steps.Add("reserve"); return Result.Success; })
            .Check(x => { steps.Add("charge"); return R.Fail(Boom); })
            .Check(x => { steps.Add("mail"); return Result.Success; });

        Assert.Same(Boom, R.Error(result));
        Assert.Equal(new[] { "reserve", "charge" }, steps);
    }

    [Fact]
    public void Check_unpacks_a_tuple_and_keeps_it()
    {
        var seen = "";
        var result = R.Ok("Ada")
            .Combine(name => R.Ok(name.Length))
            .Check((name, length) => { seen = $"{name}:{length}"; return Result.Success; })
            .Map((name, length) => length);

        Assert.Equal("Ada:3", seen);
        Assert.Equal(3, R.Value(result));
    }

    [Fact]
    public async Task CheckAsync_keeps_the_value_or_takes_the_error()
    {
        var kept = await R.Ok(2).CheckAsync(async x => { await Task.Yield(); return Result.Success; });
        Assert.Equal(2, R.Value(kept));

        var failed = await R.Ok(2).CheckAsync(x => Task.FromResult(R.Fail<string>(Boom)));
        Assert.Same(Boom, R.Error(failed));

        bool ran = false;
        var skipped = await R.Fail<int>(Boom).CheckAsync(x => { ran = true; return Task.FromResult(Result.Success); });
        Assert.Same(Boom, R.Error(skipped));
        Assert.False(ran);
    }

    [Fact]
    public async Task Check_and_CheckAsync_on_an_async_chain()
    {
        var steps = new List<string>();
        var result = await Task.FromResult(R.Ok(7))
            .Check(x => { steps.Add($"sync {x}"); return Result.Success; })
            .CheckAsync(async x => { await Task.Yield(); steps.Add($"async {x}"); return R.Ok("receipt"); })
            .Check(x => R.Ok(true))
            .Map(x => x * 2);

        Assert.Equal(14, R.Value(result));
        Assert.Equal(new[] { "sync 7", "async 7" }, steps);

        var failed = await Task.FromResult(R.Ok(7)).CheckAsync(x => Task.FromResult(R.Fail(Boom)));
        Assert.Same(Boom, R.Error(failed));
    }
}
