using System.Globalization;

namespace Railway;

/// <summary>
/// <c>Result.TimeoutAsync</c>: gives a step a time limit, and turns an overrun into a <see cref="TimeoutError"/>.
/// Because that error is transient, it combines with <c>Result.RetryAsync</c> into a limit per attempt.
/// </summary>
public static class ResultTimeout
{
    extension(Result)
    {
        /// <summary>
        /// Runs <paramref name="step"/> with a token that is cancelled after <paramref name="timeout"/>, and
        /// returns a <see cref="TimeoutError"/> when the step stops because of it. The step must pass the
        /// token on (to the database, HttpClient and so on); a step that ignores it runs to its end.
        /// </summary>
        /// <param name="step">The operation; it gets a token that combines the time limit and <paramref name="cancellationToken"/>.</param>
        /// <param name="timeout">How long the step may take, or <see cref="Timeout.InfiniteTimeSpan"/> for no limit.</param>
        /// <param name="cancellationToken">
        /// The caller's own cancellation. It is never turned into an error: the
        /// <see cref="OperationCanceledException"/> keeps propagating, as everywhere in Railway.
        /// </param>
        /// <param name="timeProvider">The clock for the limit; replace it in tests. Default <see cref="TimeProvider.System"/>.</param>
        /// <returns>The step's result, or a <see cref="TimeoutError"/> when the time limit stopped it.</returns>
        /// <example>
        /// <code>
        /// // A limit of 2 seconds per attempt, retried because TimeoutError is transient:
        /// var rates = await Result.RetryAsync(
        ///     ct => Result.TimeoutAsync(t => exchangeRates.GetAsync("EUR", t), TimeSpan.FromSeconds(2), ct),
        ///     cancellationToken: cancellationToken);
        /// </code>
        /// </example>
        public static async Task<Result<T>> TimeoutAsync<T>(
            Func<CancellationToken, Task<Result<T>>> step,
            TimeSpan timeout,
            CancellationToken cancellationToken = default,
            TimeProvider? timeProvider = null)
        {
            ArgumentNullException.ThrowIfNull(step);
            TimeLimit.Validate(timeout);
            using var limit = new CancellationTokenSource(timeout, timeProvider ?? TimeProvider.System);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
            try
            {
                return await step(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (TimeLimit.Expired(limit, cancellationToken))
            {
                return new Result<T>(TimeLimit.Error(timeout));
            }
        }

        /// <summary>TimeoutAsync for a step without a value, such as a save.</summary>
        /// <param name="step">The operation; it gets a token that combines the time limit and <paramref name="cancellationToken"/>.</param>
        /// <param name="timeout">How long the step may take, or <see cref="Timeout.InfiniteTimeSpan"/> for no limit.</param>
        /// <param name="cancellationToken">The caller's own cancellation; never turned into an error.</param>
        /// <param name="timeProvider">The clock for the limit; replace it in tests. Default <see cref="TimeProvider.System"/>.</param>
        /// <returns>The step's result, or a <see cref="TimeoutError"/> when the time limit stopped it.</returns>
        public static async Task<Result> TimeoutAsync(
            Func<CancellationToken, Task<Result>> step,
            TimeSpan timeout,
            CancellationToken cancellationToken = default,
            TimeProvider? timeProvider = null)
        {
            ArgumentNullException.ThrowIfNull(step);
            TimeLimit.Validate(timeout);
            using var limit = new CancellationTokenSource(timeout, timeProvider ?? TimeProvider.System);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
            try
            {
                return await step(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (TimeLimit.Expired(limit, cancellationToken))
            {
                return new Result(TimeLimit.Error(timeout));
            }
        }
    }
}

internal static class TimeLimit
{
    internal static void Validate(TimeSpan timeout)
    {
        if (timeout != Timeout.InfiniteTimeSpan)
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero, nameof(timeout));
    }

    /// <summary>True when the limit stopped the step, not the caller: the caller's cancellation keeps propagating.</summary>
    internal static bool Expired(CancellationTokenSource limit, CancellationToken caller) =>
        limit.IsCancellationRequested && !caller.IsCancellationRequested;

    internal static TimeoutError Error(TimeSpan timeout) =>
        new(string.Create(CultureInfo.InvariantCulture, $"The operation did not finish within {timeout.TotalSeconds:0.###} s"));
}
