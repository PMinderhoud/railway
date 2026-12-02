namespace Railway;

internal static class Parallelism
{
    /// <summary>Runs <paramref name="func"/> on every item, at most <paramref name="maxDegreeOfParallelism"/> at once, and keeps the results in item order.</summary>
    internal static async Task<Result<U>[]> RunAllAsync<T, U>(
        IEnumerable<T> items,
        Func<T, CancellationToken, Task<Result<U>>> func,
        int maxDegreeOfParallelism,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(func);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDegreeOfParallelism, 1);

        var list = items as IReadOnlyList<T> ?? items.ToList();
        var results = new Result<U>[list.Count];
        var options = new ParallelOptions { MaxDegreeOfParallelism = maxDegreeOfParallelism, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(Enumerable.Range(0, list.Count), options, async (index, token) =>
            results[index] = await func(list[index], token).ConfigureAwait(false)).ConfigureAwait(false);
        return results;
    }
}

/// <summary>Turns lists of results into one result: all or nothing, all errors, or both sides kept.</summary>
public static class ResultCollectionExtensions
{
    extension<T>(IEnumerable<Result<T>> results)
    {
        /// <summary>All or nothing: one result with every value, or the first error.</summary>
        public Result<IReadOnlyList<T>> Sequence()
        {
            ArgumentNullException.ThrowIfNull(results);
            var values = new List<T>();
            foreach (var result in results)
            {
                switch (result.Value)
                {
                    case Ok<T> ok:
                        values.Add(ok.Value);
                        break;
                    case Error error:
                        return new Result<IReadOnlyList<T>>(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

            return new Result<IReadOnlyList<T>>(new Ok<IReadOnlyList<T>>(values));
        }

        /// <summary>
        /// Like <c>Sequence</c>, but collects every error. Validation errors are merged into one
        /// <see cref="ValidationError"/>; other mixes become an <see cref="AggregateError"/>.
        /// </summary>
        public Result<IReadOnlyList<T>> SequenceAll()
        {
            ArgumentNullException.ThrowIfNull(results);
            var values = new List<T>();
            var errors = new List<Error>();
            foreach (var result in results)
            {
                switch (result.Value)
                {
                    case Ok<T> ok:
                        values.Add(ok.Value);
                        break;
                    case Error error:
                        errors.Add(error);
                        break;
                    default:
                        throw ResultInternal.Empty();
                }
            }

            return errors.Count == 0
                ? new Result<IReadOnlyList<T>>(new Ok<IReadOnlyList<T>>(values))
                : new Result<IReadOnlyList<T>>(ErrorAggregation.Combine(errors));
        }

        /// <summary>Splits results into the values and the errors, without either blocking the other.</summary>
        public (IReadOnlyList<T> Ok, IReadOnlyList<Error> Errors) Partition()
        {
            ArgumentNullException.ThrowIfNull(results);
            var values = new List<T>();
            var errors = new List<Error>();
            foreach (var result in results)
            {
                switch (result.Value)
                {
                    case Ok<T> ok:
                        values.Add(ok.Value);
                        break;
                    case Error error:
                        errors.Add(error);
                        break;
                    default:
                        throw ResultInternal.Empty();
                }
            }

            return (values, errors);
        }
    }

    extension<T>(IEnumerable<T> items)
    {
        /// <summary>
        /// Applies <paramref name="func"/> to every item and stops at the first error.
        /// Items after the first error are not processed.
        /// </summary>
        public Result<IReadOnlyList<U>> Traverse<U>(Func<T, Result<U>> func)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(func);
            return items.Select(func).Sequence();
        }

        /// <summary>Applies <paramref name="func"/> to every item and stops at the first error, awaiting each in turn.</summary>
        public async Task<Result<IReadOnlyList<U>>> TraverseAsync<U>(Func<T, Task<Result<U>>> func)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(func);
            var values = new List<U>();
            foreach (var item in items)
            {
                var result = await func(item).ConfigureAwait(false);
                switch (result.Value)
                {
                    case Ok<U> ok:
                        values.Add(ok.Value);
                        break;
                    case Error error:
                        return new Result<IReadOnlyList<U>>(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

            return new Result<IReadOnlyList<U>>(new Ok<IReadOnlyList<U>>(values));
        }

        /// <summary>
        /// Like <c>Traverse</c>, but processes every item and collects every error, such as validating
        /// each line of an order. Validation errors are merged into one <see cref="ValidationError"/>;
        /// other mixes become an <see cref="AggregateError"/>.
        /// </summary>
        public Result<IReadOnlyList<U>> TraverseAll<U>(Func<T, Result<U>> func)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(func);
            return items.Select(func).SequenceAll();
        }

        /// <summary>Like <c>TraverseAsync</c>, but processes every item and collects every error, awaiting each in turn.</summary>
        public async Task<Result<IReadOnlyList<U>>> TraverseAllAsync<U>(Func<T, Task<Result<U>>> func)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(func);
            var results = new List<Result<U>>();
            foreach (var item in items)
                results.Add(await func(item).ConfigureAwait(false));
            return results.SequenceAll();
        }

        /// <summary>
        /// Like <c>TraverseAsync</c>, but runs up to <paramref name="maxDegreeOfParallelism"/> items at the same time,
        /// such as a batch of HTTP calls. At the first error it starts no new items and cancels the running ones
        /// through their token. The values keep the order of the items.
        /// </summary>
        /// <param name="func">The step for one item; it gets a token that is cancelled at the first error or by <paramref name="cancellationToken"/>.</param>
        /// <param name="maxDegreeOfParallelism">How many items may run at the same time; at least 1. Pick it for what the service you call can take.</param>
        /// <param name="cancellationToken">Your own cancellation; it keeps propagating, as everywhere in Railway.</param>
        /// <returns>Every value in item order, or an error: the earliest item's, of those that failed before the rest was cancelled.</returns>
        public async Task<Result<IReadOnlyList<U>>> TraverseParallelAsync<U>(
            Func<T, CancellationToken, Task<Result<U>>> func,
            int maxDegreeOfParallelism,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(func);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxDegreeOfParallelism, 1);

            var list = items as IReadOnlyList<T> ?? items.ToList();
            var values = new U[list.Count];
            var gate = new object();
            Error? firstError = null;
            int firstErrorIndex = int.MaxValue;

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var options = new ParallelOptions { MaxDegreeOfParallelism = maxDegreeOfParallelism, CancellationToken = stop.Token };
            try
            {
                await Parallel.ForEachAsync(Enumerable.Range(0, list.Count), options, async (index, token) =>
                {
                    var result = await func(list[index], token).ConfigureAwait(false);
                    switch (result.Value)
                    {
                        case Ok<U> ok:
                            values[index] = ok.Value;
                            break;
                        case Error error:
                            lock (gate)
                            {
                                if (index < firstErrorIndex)
                                    (firstErrorIndex, firstError) = (index, error);
                            }

                            await stop.CancelAsync().ConfigureAwait(false);
                            break;
                        default:
                            throw ResultInternal.Empty();
                    }
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (firstError is not null && !cancellationToken.IsCancellationRequested)
            {
                // Stopped by the first error, not by the caller: the error is the outcome.
            }

            return firstError is not null
                ? new Result<IReadOnlyList<U>>(firstError)
                : new Result<IReadOnlyList<U>>(new Ok<IReadOnlyList<U>>(values));
        }

        /// <summary>TraverseParallelAsync for a step that does not take a cancellation token; <paramref name="cancellationToken"/> still stops new items.</summary>
        /// <param name="func">The step for one item.</param>
        /// <param name="maxDegreeOfParallelism">How many items may run at the same time; at least 1.</param>
        /// <param name="cancellationToken">Your own cancellation; it keeps propagating.</param>
        /// <returns>Every value in item order, or an error: the earliest item's, of those that failed before the rest was cancelled.</returns>
        public Task<Result<IReadOnlyList<U>>> TraverseParallelAsync<U>(
            Func<T, Task<Result<U>>> func,
            int maxDegreeOfParallelism,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(func);
            return items.TraverseParallelAsync((item, _) => func(item), maxDegreeOfParallelism, cancellationToken);
        }

        /// <summary>
        /// Like <c>TraverseAllAsync</c>, but runs up to <paramref name="maxDegreeOfParallelism"/> items at the same
        /// time. Every item runs, and every error is collected the way <c>SequenceAll</c> does.
        /// </summary>
        /// <param name="func">The step for one item; it gets <paramref name="cancellationToken"/>.</param>
        /// <param name="maxDegreeOfParallelism">How many items may run at the same time; at least 1.</param>
        /// <param name="cancellationToken">Your own cancellation; it keeps propagating.</param>
        /// <returns>Every value in item order, or every error combined into one.</returns>
        public async Task<Result<IReadOnlyList<U>>> TraverseAllParallelAsync<U>(
            Func<T, CancellationToken, Task<Result<U>>> func,
            int maxDegreeOfParallelism,
            CancellationToken cancellationToken = default) =>
            (await Parallelism.RunAllAsync(items, func, maxDegreeOfParallelism, cancellationToken).ConfigureAwait(false)).SequenceAll();

        /// <summary>TraverseAllParallelAsync for a step that does not take a cancellation token.</summary>
        /// <param name="func">The step for one item.</param>
        /// <param name="maxDegreeOfParallelism">How many items may run at the same time; at least 1.</param>
        /// <param name="cancellationToken">Your own cancellation; it keeps propagating.</param>
        /// <returns>Every value in item order, or every error combined into one.</returns>
        public Task<Result<IReadOnlyList<U>>> TraverseAllParallelAsync<U>(
            Func<T, Task<Result<U>>> func,
            int maxDegreeOfParallelism,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(func);
            return items.TraverseAllParallelAsync((item, _) => func(item), maxDegreeOfParallelism, cancellationToken);
        }

        /// <summary>
        /// Runs an async step on every item and splits the outcomes into the values and the errors, without either
        /// blocking the other: a batch that keeps the good ones. Awaits each item in turn.
        /// </summary>
        /// <param name="func">The step for one item.</param>
        /// <returns>The values and the errors, each in item order.</returns>
        public async Task<(IReadOnlyList<U> Ok, IReadOnlyList<Error> Errors)> PartitionAsync<U>(Func<T, Task<Result<U>>> func)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(func);
            var results = new List<Result<U>>();
            foreach (var item in items)
                results.Add(await func(item).ConfigureAwait(false));
            return results.Partition();
        }

        /// <summary>
        /// Like <c>PartitionAsync</c>, but runs up to <paramref name="maxDegreeOfParallelism"/> items at the same time.
        /// Every item runs.
        /// </summary>
        /// <param name="func">The step for one item; it gets <paramref name="cancellationToken"/>.</param>
        /// <param name="maxDegreeOfParallelism">How many items may run at the same time; at least 1.</param>
        /// <param name="cancellationToken">Your own cancellation; it keeps propagating.</param>
        /// <returns>The values and the errors, each in item order.</returns>
        public async Task<(IReadOnlyList<U> Ok, IReadOnlyList<Error> Errors)> PartitionParallelAsync<U>(
            Func<T, CancellationToken, Task<Result<U>>> func,
            int maxDegreeOfParallelism,
            CancellationToken cancellationToken = default) =>
            (await Parallelism.RunAllAsync(items, func, maxDegreeOfParallelism, cancellationToken).ConfigureAwait(false)).Partition();

        /// <summary>PartitionParallelAsync for a step that does not take a cancellation token.</summary>
        /// <param name="func">The step for one item.</param>
        /// <param name="maxDegreeOfParallelism">How many items may run at the same time; at least 1.</param>
        /// <param name="cancellationToken">Your own cancellation; it keeps propagating.</param>
        /// <returns>The values and the errors, each in item order.</returns>
        public Task<(IReadOnlyList<U> Ok, IReadOnlyList<Error> Errors)> PartitionParallelAsync<U>(
            Func<T, Task<Result<U>>> func,
            int maxDegreeOfParallelism,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(func);
            return items.PartitionParallelAsync((item, _) => func(item), maxDegreeOfParallelism, cancellationToken);
        }
    }

    extension(IEnumerable<Result> results)
    {
        /// <summary>All or nothing for results without a value: success, or the first error.</summary>
        public Result Sequence()
        {
            ArgumentNullException.ThrowIfNull(results);
            foreach (var result in results)
            {
                switch (result.Value)
                {
                    case Ok:
                        break;
                    case Error error:
                        return new Result(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

            return Result.Success;
        }

        /// <summary>Like <c>Sequence</c>, but collects every error.</summary>
        public Result SequenceAll()
        {
            ArgumentNullException.ThrowIfNull(results);
            var errors = new List<Error>();
            foreach (var result in results)
            {
                switch (result.Value)
                {
                    case Ok:
                        break;
                    case Error error:
                        errors.Add(error);
                        break;
                    default:
                        throw ResultInternal.Empty();
                }
            }

            return errors.Count == 0 ? Result.Success : new Result(ErrorAggregation.Combine(errors));
        }
    }
}
