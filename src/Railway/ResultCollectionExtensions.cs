namespace Railway;

/// <summary>Turns lists of results into one result: all or nothing, all errors, or both sides kept.</summary>
public static class ResultCollectionExtensions
{
    /// <summary>All or nothing: one result with every value, or the first error.</summary>
    public static Result<IReadOnlyList<T>> Sequence<T>(this IEnumerable<Result<T>> results)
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

    /// <summary>All or nothing for results without a value: success, or the first error.</summary>
    public static Result Sequence(this IEnumerable<Result> results)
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

    /// <summary>
    /// Applies <paramref name="func"/> to every item and stops at the first error.
    /// Items after the first error are not processed.
    /// </summary>
    public static Result<IReadOnlyList<U>> Traverse<T, U>(this IEnumerable<T> items, Func<T, Result<U>> func)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(func);
        return items.Select(func).Sequence();
    }

    /// <summary>Applies <paramref name="func"/> to every item and stops at the first error, awaiting each in turn.</summary>
    public static async Task<Result<IReadOnlyList<U>>> TraverseAsync<T, U>(this IEnumerable<T> items, Func<T, Task<Result<U>>> func)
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
    /// Like <see cref="Sequence{T}"/>, but collects every error. Validation errors are merged into one
    /// <see cref="ValidationError"/>; other mixes become an <see cref="AggregateError"/>.
    /// </summary>
    public static Result<IReadOnlyList<T>> SequenceAll<T>(this IEnumerable<Result<T>> results)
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

    /// <summary>Like <see cref="Sequence(IEnumerable{Result})"/>, but collects every error.</summary>
    public static Result SequenceAll(this IEnumerable<Result> results)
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

    /// <summary>Splits results into the values and the errors, without either blocking the other.</summary>
    public static (IReadOnlyList<T> Ok, IReadOnlyList<Error> Errors) Partition<T>(this IEnumerable<Result<T>> results)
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
