namespace Railway;

/// <summary>How <c>Result.RetryAsync</c> retries. Every setting has a default, so <c>new RetryOptions()</c> works.</summary>
public sealed record class RetryOptions
{
    /// <summary>The options used when none are given.</summary>
    public static RetryOptions Default { get; } = new();

    /// <summary>How many times the step runs at most, the first run included. Default 3.</summary>
    public int MaxAttempts { get; init; } = 3;

    /// <summary>The wait before the first retry; it doubles for every next retry. Default 200 ms.</summary>
    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// The longest wait between two attempts. Default 30 seconds. An error that asks for a longer
    /// <c>RetryAfter</c> is returned at once instead of being retried.
    /// </summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Spreads the backoff randomly over 50% to 100% of its value, so many callers do not retry at
    /// the same moment. Never applied to an error's own <c>RetryAfter</c>. Default true.
    /// </summary>
    public bool Jitter { get; init; } = true;

    /// <summary>Which errors are retried. Default: those that are <see cref="Error.IsTransient"/>.</summary>
    public Func<Error, bool>? ShouldRetry { get; init; }

    /// <summary>Called before each wait with the error, the attempt that failed (1-based) and the wait, such as for logging.</summary>
    public Action<Error, int, TimeSpan>? OnRetry { get; init; }

    /// <summary>The clock for the waits; replace it in tests. Default <see cref="TimeProvider.System"/>.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
}

/// <summary>
/// <c>Result.RetryAsync</c>: runs a step again while it fails with a transient error. Cancellation is
/// never caught, and neither are exceptions from the step: wrap code that throws in
/// <c>Result.TryAsync</c> inside the step.
/// </summary>
public static class ResultRetry
{
    extension(Result)
    {
        /// <summary>
        /// Runs <paramref name="step"/> and runs it again while it fails with an error that
        /// <see cref="RetryOptions.ShouldRetry"/> accepts, waiting between attempts. Returns the first
        /// success, the first error that is not retried, or the last error when attempts run out.
        /// </summary>
        /// <param name="step">The operation; it gets <paramref name="cancellationToken"/>.</param>
        /// <param name="options">How to retry; <see cref="RetryOptions.Default"/> when null.</param>
        /// <param name="cancellationToken">Cancels the step and the waits.</param>
        public static async Task<Result<T>> RetryAsync<T>(
            Func<CancellationToken, Task<Result<T>>> step,
            RetryOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(step);
            return await RetryPolicy.RunAsync(step, result => result is Error error ? error : null, options, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>RetryAsync for a step that does not take a cancellation token; the token still cancels the waits.</summary>
        public static Task<Result<T>> RetryAsync<T>(
            Func<Task<Result<T>>> step,
            RetryOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(step);
            return Result.RetryAsync(_ => step(), options, cancellationToken);
        }

        /// <summary>RetryAsync for a step without a value, such as a save.</summary>
        public static async Task<Result> RetryAsync(
            Func<CancellationToken, Task<Result>> step,
            RetryOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(step);
            return await RetryPolicy.RunAsync(step, result => result is Error error ? error : null, options, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>RetryAsync for a step without a value that does not take a cancellation token.</summary>
        public static Task<Result> RetryAsync(
            Func<Task<Result>> step,
            RetryOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(step);
            return Result.RetryAsync(_ => step(), options, cancellationToken);
        }
    }
}

internal static class RetryPolicy
{
    // The retry loop for Result<T> and Result alike; errorOf reads the error of either.
    internal static async Task<TResult> RunAsync<TResult>(
        Func<CancellationToken, Task<TResult>> step, Func<TResult, Error?> errorOf, RetryOptions? options, CancellationToken cancellationToken)
    {
        options = Validate(options);
        for (int attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await step(cancellationToken).ConfigureAwait(false);
            if (errorOf(result) is not { } error || !await WaitAsync(error, attempt, options, cancellationToken).ConfigureAwait(false))
                return result;
        }
    }

    internal static RetryOptions Validate(RetryOptions? options)
    {
        options ??= RetryOptions.Default;
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxAttempts, 1, nameof(RetryOptions.MaxAttempts));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.BaseDelay, TimeSpan.Zero, nameof(RetryOptions.BaseDelay));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxDelay, TimeSpan.Zero, nameof(RetryOptions.MaxDelay));
        ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(RetryOptions.TimeProvider));
        return options;
    }

    /// <summary>Waits before the next attempt, or returns false when <paramref name="error"/> should be returned.</summary>
    internal static async Task<bool> WaitAsync(Error error, int attempt, RetryOptions options, CancellationToken cancellationToken)
    {
        if (attempt >= options.MaxAttempts)
            return false;
        if (!(options.ShouldRetry?.Invoke(error) ?? error.IsTransient))
            return false;
        if (Delay(error, attempt, options) is not { } delay)
            return false;

        options.OnRetry?.Invoke(error, attempt, delay);
        if (delay > TimeSpan.Zero)
            await Task.Delay(delay, options.TimeProvider, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>The wait after a failed attempt, or null when the error asks for longer than <see cref="RetryOptions.MaxDelay"/>.</summary>
    internal static TimeSpan? Delay(Error error, int attempt, RetryOptions options)
    {
        TimeSpan? retryAfter = error switch
        {
            UnavailableError e => e.RetryAfter,
            RateLimitedError e => e.RetryAfter,
            _ => null,
        };
        if (retryAfter is { } asked)
            return asked > options.MaxDelay ? null : asked;

        // 2^30 times any delay is past MaxDelay; a larger power overflows to infinity, and 0 × infinity is NaN.
        double ms = options.BaseDelay.TotalMilliseconds * Math.Pow(2, Math.Min(attempt - 1, 30));
        if (options.Jitter)
            ms *= 0.5 + Random.Shared.NextDouble() * 0.5;
        return TimeSpan.FromMilliseconds(Math.Min(ms, options.MaxDelay.TotalMilliseconds));
    }
}
