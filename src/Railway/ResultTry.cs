namespace Railway;

/// <summary>
/// <c>Result.Try</c>: wraps code you do not own that throws. Cancellation is never caught:
/// an <see cref="OperationCanceledException"/> keeps propagating, so it can stop the whole chain.
/// </summary>
public static class ResultTry
{
    extension(Result)
    {
        /// <summary>Runs <paramref name="func"/> and returns its value, or an error built from the exception it throws.</summary>
        /// <param name="func">The code to run.</param>
        /// <param name="onError">Builds the error from the exception; by default an <see cref="UnexpectedError"/>.</param>
        public static Result<T> Try<T>(Func<T> func, Func<Exception, Error>? onError = null)
        {
            ArgumentNullException.ThrowIfNull(func);
            try
            {
                return new Result<T>(new Ok<T>(func()));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new Result<T>(onError?.Invoke(ex) ?? new UnexpectedError(ex));
            }
        }

        /// <summary>Runs <paramref name="action"/>, or returns an error built from the exception it throws.</summary>
        public static Result Try(Action action, Func<Exception, Error>? onError = null)
        {
            ArgumentNullException.ThrowIfNull(action);
            try
            {
                action();
                return Result.Success;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new Result(onError?.Invoke(ex) ?? new UnexpectedError(ex));
            }
        }

        /// <summary>Awaits <paramref name="func"/> and returns its value, or an error built from the exception it throws.</summary>
        public static async Task<Result<T>> TryAsync<T>(Func<Task<T>> func, Func<Exception, Error>? onError = null)
        {
            ArgumentNullException.ThrowIfNull(func);
            try
            {
                return new Result<T>(new Ok<T>(await func().ConfigureAwait(false)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new Result<T>(onError?.Invoke(ex) ?? new UnexpectedError(ex));
            }
        }

        /// <summary>Awaits <paramref name="func"/>, or returns an error built from the exception it throws.</summary>
        public static async Task<Result> TryAsync(Func<Task> func, Func<Exception, Error>? onError = null)
        {
            ArgumentNullException.ThrowIfNull(func);
            try
            {
                await func().ConfigureAwait(false);
                return Result.Success;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new Result(onError?.Invoke(ex) ?? new UnexpectedError(ex));
            }
        }
    }
}
