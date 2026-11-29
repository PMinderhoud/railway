namespace Railway;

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
