namespace Railway.Tests;

public class RetryTests
{
    private static readonly RetryOptions NoWait = new() { BaseDelay = TimeSpan.Zero };

    /// <summary>A step that fails with the given errors in turn, then succeeds with the attempt number.</summary>
    private static Func<CancellationToken, Task<Result<int>>> FailingFirst(List<int> calls, params Error[] errors) =>
        _ =>
        {
            calls.Add(calls.Count + 1);
            int attempt = calls.Count;
            return Task.FromResult(attempt <= errors.Length ? R.Fail<int>(errors[attempt - 1]) : R.Ok(attempt));
        };

    [Fact]
    public async Task A_transient_error_is_retried_until_it_succeeds()
    {
        var calls = new List<int>();
        var result = await Result.RetryAsync(FailingFirst(calls, new TimeoutError(), new UnavailableError()), NoWait);

        Assert.Equal(3, R.Value(result));
        Assert.Equal(3, calls.Count);
    }

    [Fact]
    public async Task Many_attempts_without_a_delay_keep_retrying()
    {
        // Past attempt 1025, 2^(attempt-1) is infinity, and 0 × infinity used to make a NaN delay that threw.
        var calls = new List<int>();
        var errors = Enumerable.Repeat<Error>(new TimeoutError(), 1100).ToArray();
        var result = await Result.RetryAsync(FailingFirst(calls, errors), NoWait with { MaxAttempts = 1200 });

        Assert.Equal(1101, R.Value(result));
    }

    [Fact]
    public async Task A_success_is_not_retried()
    {
        var calls = new List<int>();
        var result = await Result.RetryAsync(FailingFirst(calls), NoWait);

        Assert.Equal(1, R.Value(result));
        Assert.Single(calls);
    }

    [Fact]
    public async Task An_error_that_is_not_transient_is_returned_at_once()
    {
        var calls = new List<int>();
        var notFound = new NotFoundError("User", 1);
        var result = await Result.RetryAsync(FailingFirst(calls, notFound), NoWait);

        Assert.Same(notFound, R.Error(result));
        Assert.Single(calls);
    }

    [Fact]
    public async Task The_last_error_is_returned_when_attempts_run_out()
    {
        var calls = new List<int>();
        var last = new TimeoutError("third");
        var result = await Result.RetryAsync(
            FailingFirst(calls, new TimeoutError(), new TimeoutError(), last, new TimeoutError()), NoWait);

        Assert.Same(last, R.Error(result));
        Assert.Equal(3, calls.Count);
    }

    [Fact]
    public async Task MaxAttempts_sets_the_number_of_runs()
    {
        var calls = new List<int>();
        await Result.RetryAsync(FailingFirst(calls, Enumerable.Repeat<Error>(new TimeoutError(), 10).ToArray()),
            NoWait with { MaxAttempts = 5 });

        Assert.Equal(5, calls.Count);
    }

    [Fact]
    public async Task ShouldRetry_picks_the_errors_to_retry()
    {
        var calls = new List<int>();
        var result = await Result.RetryAsync(FailingFirst(calls, new ConflictError()),
            NoWait with { ShouldRetry = e => e is ConflictError });

        Assert.Equal(2, R.Value(result));
    }

    [Fact]
    public async Task The_backoff_doubles_and_is_capped_without_jitter()
    {
        var waits = new List<TimeSpan>();
        var options = new RetryOptions
        {
            MaxAttempts = 5,
            BaseDelay = TimeSpan.FromMilliseconds(1),
            MaxDelay = TimeSpan.FromMilliseconds(3),
            Jitter = false,
            OnRetry = (_, _, wait) => waits.Add(wait),
        };

        await Result.RetryAsync(FailingFirst([], Enumerable.Repeat<Error>(new TimeoutError(), 10).ToArray()), options);

        Assert.Equal(new[] { 1.0, 2.0, 3.0, 3.0 }, waits.Select(w => w.TotalMilliseconds));
    }

    [Fact]
    public async Task Jitter_keeps_the_wait_between_half_and_the_full_backoff()
    {
        var waits = new List<TimeSpan>();
        var options = new RetryOptions
        {
            MaxAttempts = 20,
            BaseDelay = TimeSpan.FromMilliseconds(1),
            MaxDelay = TimeSpan.FromMilliseconds(1),
            OnRetry = (_, attempt, wait) => waits.Add(wait),
        };

        await Result.RetryAsync(FailingFirst([], Enumerable.Repeat<Error>(new TimeoutError(), 30).ToArray()), options);

        Assert.All(waits, w => Assert.InRange(w.TotalMilliseconds, 0.5, 1.0));
    }

    [Fact]
    public async Task The_errors_RetryAfter_is_used_instead_of_the_backoff()
    {
        var waits = new List<(int Attempt, TimeSpan Wait)>();
        var options = NoWait with { OnRetry = (_, attempt, wait) => waits.Add((attempt, wait)) };

        var result = await Result.RetryAsync(
            FailingFirst([], new RateLimitedError(TimeSpan.FromMilliseconds(5))), options);

        Assert.Equal(2, R.Value(result));
        Assert.Equal(new[] { (1, TimeSpan.FromMilliseconds(5)) }, waits);
    }

    [Fact]
    public async Task A_RetryAfter_longer_than_MaxDelay_returns_the_error_at_once()
    {
        var calls = new List<int>();
        var error = new UnavailableError(TimeSpan.FromHours(1));
        var result = await Result.RetryAsync(FailingFirst(calls, error), NoWait);

        Assert.Same(error, R.Error(result));
        Assert.Single(calls);
    }

    [Fact]
    public async Task The_step_gets_the_cancellation_token()
    {
        using var cts = new CancellationTokenSource();
        CancellationToken seen = default;
        await Result.RetryAsync(ct => { seen = ct; return Task.FromResult(R.Ok(1)); }, cancellationToken: cts.Token);

        Assert.Equal(cts.Token, seen);
    }

    [Fact]
    public async Task Cancellation_stops_the_wait_and_is_not_caught()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var options = new RetryOptions { BaseDelay = TimeSpan.FromSeconds(30), Jitter = false };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Result.RetryAsync(() => Task.FromResult(R.Fail<int>(new TimeoutError())), options, cts.Token));
    }

    [Fact]
    public async Task An_already_cancelled_token_never_runs_the_step()
    {
        bool ran = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Result.RetryAsync(() => { ran = true; return Task.FromResult(R.Ok(1)); },
                cancellationToken: new CancellationToken(canceled: true)));

        Assert.False(ran);
    }

    [Fact]
    public async Task A_result_without_a_value_is_retried_too()
    {
        int calls = 0;
        var result = await Result.RetryAsync(
            ct => Task.FromResult(++calls < 3 ? R.Fail(new TimeoutError()) : Result.Success), NoWait);

        Assert.Equal("ok", result.Match(() => "ok", e => e.Code));
        Assert.Equal(3, calls);

        var withoutToken = await Result.RetryAsync(() => Task.FromResult(R.Fail(new ForbiddenError())), NoWait);
        Assert.IsType<ForbiddenError>(R.Error(withoutToken));
    }

    [Fact]
    public async Task Invalid_options_are_rejected()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Result.RetryAsync(() => Task.FromResult(R.Ok(1)), new RetryOptions { MaxAttempts = 0 }));
    }
}
