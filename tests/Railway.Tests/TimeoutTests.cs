namespace Railway.Tests;

public class TimeoutTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(30);

    private static async Task<Result<int>> Hang(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return R.Ok(1);
    }

    [Fact]
    public async Task A_step_that_finishes_in_time_keeps_its_result()
    {
        var ok = await Result.TimeoutAsync(ct => Task.FromResult(R.Ok(5)), TimeSpan.FromSeconds(5));
        Assert.Equal(5, R.Value(ok));

        var notFound = new NotFoundError("User", 1);
        var failed = await Result.TimeoutAsync(ct => Task.FromResult(R.Fail<int>(notFound)), TimeSpan.FromSeconds(5));
        Assert.Same(notFound, R.Error(failed));
    }

    [Fact]
    public async Task An_overrun_becomes_a_TimeoutError()
    {
        var result = await Result.TimeoutAsync(Hang, Short);

        var error = Assert.IsType<TimeoutError>(R.Error(result));
        Assert.Equal("The operation did not finish within 0.03 s", error.Message);
        Assert.True(error.IsTransient);
    }

    [Fact]
    public async Task The_step_gets_a_token_that_the_limit_cancels()
    {
        CancellationToken seen = default;
        await Result.TimeoutAsync(ct => { seen = ct; return Hang(ct); }, Short);

        Assert.True(seen.IsCancellationRequested);
    }

    [Fact]
    public async Task The_callers_cancellation_is_not_turned_into_an_error()
    {
        using var cts = new CancellationTokenSource(Short);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Result.TimeoutAsync(Hang, TimeSpan.FromSeconds(30), cts.Token));
    }

    [Fact]
    public async Task A_cancellation_from_inside_the_step_is_not_turned_into_an_error()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Result.TimeoutAsync<int>(ct => throw new OperationCanceledException(), TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task A_result_without_a_value_gets_a_time_limit_too()
    {
        var done = await Result.TimeoutAsync(ct => Task.FromResult(Result.Success), TimeSpan.FromSeconds(5));
        Assert.Equal("ok", done.Match(() => "ok", e => e.Code));

        var late = await Result.TimeoutAsync(async ct => { await Task.Delay(Timeout.Infinite, ct); return Result.Success; }, Short);
        Assert.IsType<TimeoutError>(R.Error(late));
    }

    [Fact]
    public async Task Together_with_RetryAsync_each_attempt_gets_its_own_limit()
    {
        int attempts = 0;
        var result = await Result.RetryAsync(
            ct => Result.TimeoutAsync(t => ++attempts < 3 ? Hang(t) : Task.FromResult(R.Ok(attempts)), Short, ct),
            new RetryOptions { BaseDelay = TimeSpan.Zero });

        Assert.Equal(3, R.Value(result));
    }

    [Fact]
    public async Task An_infinite_timeout_means_no_limit_and_a_negative_one_is_rejected()
    {
        var result = await Result.TimeoutAsync(ct => Task.FromResult(R.Ok(1)), Timeout.InfiniteTimeSpan);
        Assert.Equal(1, R.Value(result));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Result.TimeoutAsync(ct => Task.FromResult(R.Ok(1)), TimeSpan.Zero));
    }
}
