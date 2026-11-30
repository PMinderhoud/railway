namespace Railway.Tests;

public class ValueTaskTests
{
    private static readonly Error Boom = new("boom", "It broke");

    private sealed record class Order(int Id);

    /// <summary>Like EF Core's FindAsync or a cache lookup: a ValueTask that may hold null.</summary>
    private static ValueTask<Order?> FindAsync(int id) => ValueTask.FromResult(id > 0 ? new Order(id) : null);

    private static ValueTask<int?> CountAsync(int id) => ValueTask.FromResult(id > 0 ? (int?)id * 10 : null);

    private static ValueTask<Result<int>> CachedAsync(int x) => ValueTask.FromResult(x > 0 ? R.Ok(x * 2) : R.Fail<int>(Boom));

    private static ValueTask<Result> SaveAsync(int x) => ValueTask.FromResult(x > 0 ? Result.Success : R.Fail(Boom));

    [Fact]
    public async Task ToResult_with_an_error_turns_null_into_that_error()
    {
        var found = await FindAsync(7).ToResult(new NotFoundError("Order", 7));
        Assert.Equal(new Order(7), R.Value(found));

        var missing = await FindAsync(0).ToResult(new NotFoundError("Order", 0));
        Assert.IsType<NotFoundError>(R.Error(missing));
    }

    [Fact]
    public async Task ToResult_with_an_error_works_for_a_nullable_struct()
    {
        Result<int> found = await CountAsync(2).ToResult(new NotFoundError("Count", 2));
        Assert.Equal(20, R.Value(found));

        var missing = await CountAsync(0).ToResult(new NotFoundError("Count", 0));
        Assert.IsType<NotFoundError>(R.Error(missing));
    }

    [Fact]
    public async Task ToResult_without_an_error_keeps_null_as_a_value()
    {
        Result<Order?> found = await FindAsync(3).ToResult();
        Assert.Equal(new Order(3), R.Value(found));

        Result<Order?> missing = await FindAsync(0).ToResult();
        Assert.Null(R.Value(missing));

        Result<int?> none = await CountAsync(0).ToResult();
        Assert.Null(R.Value(none));
    }

    [Fact]
    public async Task ToResult_on_a_ValueTask_of_a_result_passes_it_through_and_the_chain_goes_on()
    {
        Result<int> ok = await CachedAsync(4).ToResult();
        Assert.Equal(8, R.Value(ok));

        var mapped = await CachedAsync(4).ToResult().Map(x => x + 1);
        Assert.Equal(9, R.Value(mapped));

        Result failed = await SaveAsync(0).ToResult();
        Assert.Same(Boom, R.Error(failed));
    }

    [Fact]
    public async Task ToResult_without_an_error_on_a_Task_keeps_null_as_a_value_too()
    {
        Result<Order?> found = await Task.FromResult<Order?>(new Order(1)).ToResult();
        Assert.Equal(new Order(1), R.Value(found));

        Result<Order?> missing = await Task.FromResult<Order?>(null).ToResult();
        Assert.Null(R.Value(missing));

        // A task that already produces a result is passed through, not wrapped a second time.
        Result<int> passedThrough = await Task.FromResult(R.Ok(3)).ToResult();
        Assert.Equal(3, R.Value(passedThrough));
        Result noValue = await Task.FromResult(Result.Success).ToResult();
        Assert.IsType<Ok>(noValue.Value);
    }

    [Fact]
    public async Task A_chain_starts_from_a_ValueTask_lookup()
    {
        var text = await FindAsync(5)
            .ToResult(new NotFoundError("Order", 5))
            .Map(order => order.Id)
            .Match(id => $"order {id}", e => e.Code);

        Assert.Equal("order 5", text);
    }

    [Fact]
    public async Task BindAsync_takes_a_ValueTask_step()
    {
        var bound = await R.Ok(3).BindAsync(CachedAsync);
        Assert.Equal(6, R.Value(bound));

        var failed = await R.Ok(-1).BindAsync(x => CachedAsync(x));
        Assert.Same(Boom, R.Error(failed));

        Result saved = await R.Ok(3).BindAsync(SaveAsync);
        Assert.IsType<Ok>(saved.Value);

        bool ran = false;
        var skipped = await R.Fail<int>(Boom).BindAsync(x => { ran = true; return CachedAsync(x); });
        Assert.Same(Boom, R.Error(skipped));
        Assert.False(ran);
    }

    [Fact]
    public async Task BindAsync_with_a_ValueTask_step_on_an_async_chain_and_a_tuple()
    {
        var chained = await Task.FromResult(R.Ok(2)).BindAsync(CachedAsync).BindAsync(x => CachedAsync(x));
        Assert.Equal(8, R.Value(chained));

        var tuple = await R.Ok("Ada").Combine(name => R.Ok(name.Length)).BindAsync((name, length) => CachedAsync(length));
        Assert.Equal(6, R.Value(tuple));

        var fromNoValue = await Result.Success.BindAsync(() => CachedAsync(1));
        Assert.Equal(2, R.Value(fromNoValue));
    }

    [Fact]
    public async Task CheckAsync_takes_a_ValueTask_step_and_keeps_the_value()
    {
        var kept = await R.Ok(5).CheckAsync(SaveAsync);
        Assert.Equal(5, R.Value(kept));

        var ignoredValue = await R.Ok(5).CheckAsync(CachedAsync);
        Assert.Equal(5, R.Value(ignoredValue));

        var failed = await R.Ok(-5).CheckAsync(x => SaveAsync(x));
        Assert.Same(Boom, R.Error(failed));

        var onChain = await Task.FromResult(R.Ok(5)).CheckAsync(SaveAsync).CheckAsync(x => CachedAsync(x));
        Assert.Equal(5, R.Value(onChain));
    }

    [Fact]
    public async Task An_async_lambda_still_picks_the_Task_overload()
    {
        // Both overloads fit an async lambda; the Task one wins, so existing code keeps compiling.
        var bound = await R.Ok(1).BindAsync(async x => { await Task.Yield(); return R.Ok(x + 1); });
        var checkedOk = await R.Ok(1).CheckAsync(async x => { await Task.Yield(); return Result.Success; });

        Assert.Equal(2, R.Value(bound));
        Assert.Equal(1, R.Value(checkedOk));
    }

    [Fact]
    public async Task An_async_lambda_can_ask_for_ValueTask_explicitly()
    {
        var bound = await R.Ok(1).BindAsync(async ValueTask<Result<int>> (x) => { await Task.Yield(); return R.Ok(x + 1); });
        Assert.Equal(2, R.Value(bound));
    }
}
