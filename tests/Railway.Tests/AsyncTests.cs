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
