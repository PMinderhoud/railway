namespace Railway.Tests;

public class ParallelTests
{
    /// <summary>Tracks how many steps run at the same time.</summary>
    private sealed class Concurrency
    {
        private int _running;

        public int Peak { get; private set; }

        public async Task<T> RunAsync<T>(Func<Task<T>> step)
        {
            int now = Interlocked.Increment(ref _running);
            lock (this)
                Peak = Math.Max(Peak, now);
            try
            {
                return await step();
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }
    }

    [Fact]
    public async Task TraverseParallelAsync_keeps_the_item_order_whatever_finishes_first()
    {
        var result = await new[] { 30, 10, 20 }.TraverseParallelAsync(async (ms, ct) =>
        {
            await Task.Delay(ms, ct);
            return R.Ok(ms);
        }, maxDegreeOfParallelism: 3);

        Assert.Equal(new[] { 30, 10, 20 }, R.Value(result));
    }

    [Fact]
    public async Task TraverseParallelAsync_runs_no_more_than_the_limit_at_once()
    {
        var concurrency = new Concurrency();
        var result = await Enumerable.Range(1, 12).TraverseParallelAsync(x => concurrency.RunAsync(async () =>
        {
            await Task.Delay(10);
            return R.Ok(x);
        }), maxDegreeOfParallelism: 3);

        Assert.Equal(12, R.Value(result).Count);
        Assert.InRange(concurrency.Peak, 2, 3);
    }

    [Fact]
    public async Task TraverseParallelAsync_stops_at_the_first_error_and_cancels_the_running_items()
    {
        var started = new List<int>();
        bool cancelled = false;
        var notFound = new NotFoundError("Item", 2);

        var result = await Enumerable.Range(1, 50).TraverseParallelAsync(async (x, ct) =>
        {
            lock (started)
                started.Add(x);
            if (x == 2)
                return R.Fail<int>(notFound);
            try
            {
                await Task.Delay(x == 1 ? Timeout.Infinite : 5, ct);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                throw;
            }

            return R.Ok(x);
        }, maxDegreeOfParallelism: 2);

        Assert.Same(notFound, R.Error(result));
        Assert.True(cancelled);
        Assert.True(started.Count < 50);
    }

    [Fact]
    public async Task TraverseParallelAsync_returns_the_error_of_the_earliest_failed_item()
    {
        var gate = new TaskCompletionSource();
        var result = await new[] { 1, 2 }.TraverseParallelAsync(async x =>
        {
            if (x == 1)
            {
                await gate.Task;                       // fails after item 2 has failed
                return R.Fail<int>(new ConflictError("first"));
            }

            gate.SetResult();
            await Task.Yield();
            return R.Fail<int>(new ConflictError("second"));
        }, maxDegreeOfParallelism: 2);

        Assert.Equal("first", R.Error(result).Message);
    }

    [Fact]
    public async Task TraverseParallelAsync_returns_a_later_items_error_when_it_cancelled_the_earlier_item()
    {
        var result = await new[] { 1, 2 }.TraverseParallelAsync(async (x, ct) =>
        {
            if (x == 1)
                await Task.Delay(Timeout.Infinite, ct);
            return R.Fail<int>(new ConflictError($"item {x}"));
        }, maxDegreeOfParallelism: 2);

        Assert.Equal("item 2", R.Error(result).Message);
    }

    [Fact]
    public async Task TraverseParallelAsync_lets_your_own_cancellation_propagate()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new[] { 1, 2 }.TraverseParallelAsync(async (x, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return R.Ok(x);
            }, maxDegreeOfParallelism: 2, cts.Token));
    }

    [Fact]
    public async Task TraverseAllParallelAsync_runs_every_item_and_collects_every_error()
    {
        int calls = 0;
        var result = await new[] { 1, -2, 3, -4 }.TraverseAllParallelAsync(async x =>
        {
            Interlocked.Increment(ref calls);
            await Task.Yield();
            return x > 0 ? R.Ok(x) : R.Fail<int>(new ValidationError($"x{-x}", "Negative"));
        }, maxDegreeOfParallelism: 2);

        var error = Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal(new[] { "x2", "x4" }, error.Fields.Keys.Order());
        Assert.Equal(4, calls);

        var allOk = await new[] { 3, 1, 2 }.TraverseAllParallelAsync((x, ct) => Task.FromResult(R.Ok(x * 10)), maxDegreeOfParallelism: 3);
        Assert.Equal(new[] { 30, 10, 20 }, R.Value(allOk));
    }

    [Fact]
    public async Task PartitionAsync_keeps_both_sides_in_item_order()
    {
        var (ok, errors) = await new[] { 1, -2, 3 }.PartitionAsync(async x =>
        {
            await Task.Yield();
            return x > 0 ? R.Ok(x * 10) : R.Fail<int>(new ConflictError($"{x}"));
        });

        Assert.Equal(new[] { 10, 30 }, ok);
        Assert.Equal(new[] { "-2" }, errors.Select(e => e.Message));
    }

    [Fact]
    public async Task PartitionParallelAsync_runs_every_item_within_the_limit()
    {
        var concurrency = new Concurrency();
        var (ok, errors) = await Enumerable.Range(1, 9).PartitionParallelAsync((x, ct) => concurrency.RunAsync(async () =>
        {
            await Task.Delay(10, ct);
            return x % 3 == 0 ? R.Fail<int>(new TimeoutError($"{x}")) : R.Ok(x);
        }), maxDegreeOfParallelism: 2);

        Assert.Equal(new[] { 1, 2, 4, 5, 7, 8 }, ok);
        Assert.Equal(new[] { "3", "6", "9" }, errors.Select(e => e.Message));
        Assert.InRange(concurrency.Peak, 1, 2);
    }

    [Fact]
    public async Task An_empty_list_and_an_invalid_limit()
    {
        var empty = await Array.Empty<int>().TraverseParallelAsync(x => Task.FromResult(R.Ok(x)), maxDegreeOfParallelism: 4);
        Assert.Empty(R.Value(empty));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            new[] { 1 }.TraverseParallelAsync(x => Task.FromResult(R.Ok(x)), maxDegreeOfParallelism: 0));
    }
}
