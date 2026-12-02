namespace Railway.Tests;

public class AsyncTests
{
    private static Task<Result<int>> FindAsync(int id) =>
        Task.FromResult(id > 0 ? R.Ok(id * 10) : R.Fail<int>(new NotFoundError("Item", id)));

    [Fact]
    public async Task An_async_chain_awaits_once_at_the_end()
    {
        string text = await FindAsync(1)
            .BindAsync(x => FindAsync(x))
            .Map(x => x + 1)
            .Ensure(x => x > 0, new BusinessRuleError("positive"))
            .Match(x => $"value {x}", e => e.Code);

        Assert.Equal("value 101", text);
    }

    [Fact]
    public async Task Ensure_with_an_error_factory_on_an_async_chain()
    {
        string code = await FindAsync(1)
            .Ensure(x => x > 100, x => new BusinessRuleError("too.small", $"{x}"))
            .Match(x => "ok", e => $"{e.Code}:{e.Message}");

        Assert.Equal("business_rule:10", code);
    }

    [Fact]
    public async Task EnsureAsync_with_an_error_factory()
    {
        var direct = await R.Ok(4).EnsureAsync(
            async x => { await Task.Yield(); return x > 5; },
            x => new BusinessRuleError("too.small", $"{x}"));
        Assert.Equal("4", R.Error(direct).Message);

        var chained = await FindAsync(1).EnsureAsync(
            async x => { await Task.Yield(); return x > 5; },
            x => new BusinessRuleError("too.small", $"{x}"));
        Assert.Equal(10, R.Value(chained));
    }

    [Fact]
    public async Task TapError_and_TapErrorAsync_on_an_async_chain()
    {
        var seen = new List<string>();
        var result = await FindAsync(0)
            .TapError(e => seen.Add($"sync {e.Code}"))
            .TapErrorAsync(async e => { await Task.Yield(); seen.Add($"async {e.Code}"); });

        Assert.IsType<NotFoundError>(R.Error(result));
        Assert.Equal(new[] { "sync not_found", "async not_found" }, seen);

        var direct = await R.Ok(1).TapErrorAsync(_ => { seen.Add("wrong"); return Task.CompletedTask; });
        Assert.Equal(1, R.Value(direct));
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public async Task Switch_and_SwitchAsync_on_an_async_chain()
    {
        var seen = new List<string>();
        await FindAsync(1).Switch(x => seen.Add($"ok {x}"), e => seen.Add(e.Code));
        await FindAsync(0).SwitchAsync(
            async x => { await Task.Yield(); seen.Add($"ok {x}"); },
            async e => { await Task.Yield(); seen.Add(e.Code); });
        await R.Ok(2).SwitchAsync(
            x => { seen.Add($"direct {x}"); return Task.CompletedTask; },
            e => Task.CompletedTask);

        Assert.Equal(new[] { "ok 10", "not_found", "direct 2" }, seen);
    }

    [Fact]
    public async Task Typed_MapError_TapError_and_TapErrorAsync_on_an_async_chain()
    {
        var seen = new List<string>();
        var result = await FindAsync(0)
            .TapError((ConflictError e) => seen.Add("wrong"))
            .TapError((NotFoundError e) => seen.Add($"sync {e.Resource}"))
            .TapErrorAsync(async (NotFoundError e) => { await Task.Yield(); seen.Add($"async {e.Resource}"); })
            .MapError((NotFoundError e) => new ValidationError("id", "Unknown id"));

        Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal(new[] { "sync Item", "async Item" }, seen);

        var direct = await R.Fail<int>(new TimeoutError()).TapErrorAsync((TimeoutError e) => { seen.Add("direct"); return Task.CompletedTask; });
        Assert.IsType<TimeoutError>(R.Error(direct));
        Assert.Equal("direct", seen[^1]);
    }

    [Fact]
    public async Task Recover_and_RecoverAsync_on_an_async_chain()
    {
        var fromCache = await FindAsync(0)
            .RecoverAsync(async e => { await Task.Yield(); return R.Ok(-1); })
            .Map(x => x * 2);
        Assert.Equal(-2, R.Value(fromCache));

        var typed = await FindAsync(0).Recover((NotFoundError e) => 0);
        Assert.Equal(0, R.Value(typed));

        var typedAsync = await FindAsync(0).RecoverAsync((ConflictError e) => Task.FromResult(R.Ok(5)));
        Assert.IsType<NotFoundError>(R.Error(typedAsync));
    }

    [Fact]
    public async Task RecoverAsync_on_a_result()
    {
        var recovered = await R.Fail<int>(new TimeoutError()).RecoverAsync(e => Task.FromResult(R.Ok(3)));
        Assert.Equal(3, R.Value(recovered));

        var typed = await R.Fail<int>(new TimeoutError()).RecoverAsync((TimeoutError e) => Task.FromResult(R.Ok(4)));
        Assert.Equal(4, R.Value(typed));
    }

    [Fact]
    public async Task ValueOr_on_an_async_chain()
    {
        Assert.Equal(10, await FindAsync(1).ValueOr(-1));
        Assert.Equal(-1, await FindAsync(0).ValueOr(-1));
        Assert.Equal("not_found", await FindAsync(0).Map(x => $"{x}").ValueOr(e => e.Code));
    }

    [Fact]
    public async Task An_async_chain_stops_at_the_first_error()
    {
        int calls = 0;
        string text = await FindAsync(0)
            .MapAsync(async x => { calls++; await Task.Yield(); return x; })
            .Match(x => "ok", e => e.Code);

        Assert.Equal("not_found", text);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task TapAsync_and_MatchAsync()
    {
        var seen = new List<int>();
        string text = await FindAsync(2)
            .TapAsync(async x => { await Task.Yield(); seen.Add(x); })
            .MatchAsync(x => Task.FromResult($"value {x}"), e => Task.FromResult(e.Code));

        Assert.Equal("value 20", text);
        Assert.Equal(new[] { 20 }, seen);
    }

    [Fact]
    public async Task CombineAsync_runs_the_steps_in_parallel()
    {
        var result = await Result.CombineAsync(FindAsync(1), FindAsync(2));
        Assert.Equal((10, 20), R.Value(result));
    }

    [Fact]
    public async Task CombineAsync_extension_adds_an_async_value()
    {
        var result = await FindAsync(1)
            .CombineAsync(x => FindAsync(x / 10 + 1))
            .Map((a, b) => a + b);

        Assert.Equal(30, R.Value(result));
    }

    [Fact]
    public async Task Async_steps_on_results_without_a_value()
    {
        var result = await Task.FromResult(Result.Success)
            .BindAsync(() => Task.FromResult(R.Ok("saved")));

        Assert.Equal("saved", R.Value(result));
    }
}
