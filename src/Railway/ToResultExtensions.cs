namespace Railway;

/// <summary>Turns plain values into results, so a chain can start from them.</summary>
public static class ToResultExtensions
{
    extension<T>(T value)
    {
        /// <summary>Wraps a value in <see cref="Ok{T}"/>.</summary>
        /// <remarks>
        /// A null value is kept as a success: on a <c>string?</c> or an <c>int?</c> this returns a
        /// <c>Result&lt;string?&gt;</c> or <c>Result&lt;int?&gt;</c>. To turn null into an error, pass one:
        /// <c>ToResult(error)</c>. Analyzer ROP001 warns when <typeparamref name="T"/> is already a
        /// result, an <c>Ok</c> or an <see cref="Error"/>.
        /// </remarks>
        public Result<T> ToResult() => new Ok<T>(value);
    }

    extension<T>(Result<T> result)
    {
        /// <summary>Returns the result as is: it already is a <see cref="Result{T}"/>.</summary>
        public Result<T> ToResult() => result;
    }

    extension(Result result)
    {
        /// <summary>Returns the result as is: it already is a <see cref="Result"/>.</summary>
        public Result ToResult() => result;
    }

    extension<T>(Task<Result<T>> task)
    {
        /// <summary>Returns the task as is: it already produces a <see cref="Result{T}"/>.</summary>
        public Task<Result<T>> ToResult() => task;
    }

    extension(Task<Result> task)
    {
        /// <summary>Returns the task as is: it already produces a <see cref="Result"/>.</summary>
        public Task<Result> ToResult() => task;
    }

    extension<T>(T? value) where T : class
    {
        /// <summary>Wraps a value in <see cref="Ok{T}"/>, or returns <paramref name="errorIfNull"/> when it is null.</summary>
        /// <remarks>To keep null as a successful value instead, call <c>ToResult()</c> without an error: it returns a <c>Result&lt;T?&gt;</c>.</remarks>
        public Result<T> ToResult(Error errorIfNull)
        {
            ArgumentNullException.ThrowIfNull(errorIfNull);
            return value is null ? errorIfNull : new Ok<T>(value);
        }
    }

    extension<T>(T? value) where T : struct
    {
        /// <summary>Wraps a value in <see cref="Ok{T}"/>, or returns <paramref name="errorIfNull"/> when it has no value.</summary>
        /// <remarks>To keep a missing value as a success instead, call <c>ToResult()</c> without an error: it returns a <c>Result&lt;T?&gt;</c>.</remarks>
        public Result<T> ToResult(Error errorIfNull)
        {
            ArgumentNullException.ThrowIfNull(errorIfNull);
            return value is { } v ? new Ok<T>(v) : errorIfNull;
        }
    }

    extension<T>(Task<T?> task) where T : class
    {
        /// <summary>Awaits a lookup and wraps its value, or returns <paramref name="errorIfNull"/> when it is null.</summary>
        public async Task<Result<T>> ToResult(Error errorIfNull) =>
            (await task.ConfigureAwait(false)).ToResult(errorIfNull);
    }

    extension<T>(Task<T?> task) where T : struct
    {
        /// <summary>Awaits a lookup and wraps its value, or returns <paramref name="errorIfNull"/> when it has no value.</summary>
        public async Task<Result<T>> ToResult(Error errorIfNull) =>
            (await task.ConfigureAwait(false)).ToResult(errorIfNull);
    }
}
