namespace Railway;

/// <summary>Turns plain values into results, so a chain can start from them.</summary>
public static class ToResultExtensions
{
    /// <summary>Wraps a value in <see cref="Ok{T}"/>.</summary>
    /// <remarks>Analyzer ROP001 warns when <typeparamref name="T"/> is already a result, an <c>Ok</c> or an <see cref="Error"/>.</remarks>
    public static Result<T> ToResult<T>(this T value) => new(new Ok<T>(value));

    /// <summary>Returns the result as is: it already is a <see cref="Result{T}"/>.</summary>
    public static Result<T> ToResult<T>(this Result<T> result) => result;

    /// <summary>Returns the result as is: it already is a <see cref="Result"/>.</summary>
    public static Result ToResult(this Result result) => result;

    /// <summary>Returns the task as is: it already produces a <see cref="Result{T}"/>.</summary>
    public static Task<Result<T>> ToResult<T>(this Task<Result<T>> task) => task;

    /// <summary>Returns the task as is: it already produces a <see cref="Result"/>.</summary>
    public static Task<Result> ToResult(this Task<Result> task) => task;

    /// <summary>Wraps a value in <see cref="Ok{T}"/>, or returns <paramref name="errorIfNull"/> when it is null.</summary>
    public static Result<T> ToResult<T>(this T? value, Error errorIfNull) where T : class
    {
        ArgumentNullException.ThrowIfNull(errorIfNull);
        return value is null ? new Result<T>(errorIfNull) : new Result<T>(new Ok<T>(value));
    }

    /// <summary>Wraps a value in <see cref="Ok{T}"/>, or returns <paramref name="errorIfNull"/> when it has no value.</summary>
    public static Result<T> ToResult<T>(this T? value, Error errorIfNull) where T : struct
    {
        ArgumentNullException.ThrowIfNull(errorIfNull);
        return value is { } v ? new Result<T>(new Ok<T>(v)) : new Result<T>(errorIfNull);
    }

    /// <summary>Awaits a lookup and wraps its value, or returns <paramref name="errorIfNull"/> when it is null.</summary>
    public static async Task<Result<T>> ToResult<T>(this Task<T?> task, Error errorIfNull) where T : class =>
        (await task.ConfigureAwait(false)).ToResult(errorIfNull);

    /// <summary>Awaits a lookup and wraps its value, or returns <paramref name="errorIfNull"/> when it has no value.</summary>
    public static async Task<Result<T>> ToResult<T>(this Task<T?> task, Error errorIfNull) where T : struct =>
        (await task.ConfigureAwait(false)).ToResult(errorIfNull);
}
