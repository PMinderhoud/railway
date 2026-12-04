namespace Railway;

/// <summary>
/// Inspect, read and transform an <see cref="Optional{T}"/>, and bridge it to <see cref="Result{T}"/> so that a
/// provided value is validated while a missing one passes through.
/// </summary>
public static class OptionalExtensions
{
    extension<T>(Optional<T> optional)
    {
        /// <summary>True when a value was provided, also when it is <c>null</c>.</summary>
        public bool IsSet => optional.Value is Set<T>;

        /// <summary>True when no value was provided.</summary>
        public bool IsUnset => optional.Value is Unset;

        /// <summary>Gets the provided value, for a guard in a loop or a condition. Prefer a <c>switch</c> or <c>Match</c>.</summary>
        /// <param name="value">The provided value, which may be <c>null</c>; <c>default</c> when nothing was provided.</param>
        /// <returns>True when a value was provided.</returns>
        public bool TryGetValue(out T value)
        {
            if (optional.Value is Set<T> set)
            {
                value = set.Value;
                return true;
            }

            value = default!;
            return false;
        }

        /// <summary>The provided value, or <paramref name="current"/> when nothing was provided: the PATCH rule "keep what is there".</summary>
        /// <param name="current">The value to keep when nothing was provided.</param>
        /// <returns>The provided value, which may be <c>null</c>, or <paramref name="current"/>.</returns>
        /// <example>
        /// <code>
        /// contact.Nickname = update.Nickname.ValueOr(contact.Nickname);
        /// </code>
        /// </example>
        public T ValueOr(T current) => optional.Value is Set<T> set ? set.Value : current;

        /// <summary>The provided value, or the value <paramref name="current"/> gives when nothing was provided.</summary>
        /// <param name="current">Gives the value to keep; called only when nothing was provided.</param>
        /// <returns>The provided value, which may be <c>null</c>, or what <paramref name="current"/> gives.</returns>
        public T ValueOr(Func<T> current)
        {
            ArgumentNullException.ThrowIfNull(current);
            return optional.Value is Set<T> set ? set.Value : current();
        }

        /// <summary>
        /// The provided value, or the type's default when nothing was provided: <c>null</c> for a class, <c>0</c> for an
        /// <c>int</c>. <c>ValueOr(null)</c> does not compile, because <c>null</c> also fits the overload that takes a
        /// function; this is the way to say it. A provided <c>null</c> and nothing provided both give <c>null</c>, so use
        /// <c>ValueOr</c> or a <c>switch</c> where that difference matters, as in a PATCH.
        /// </summary>
        /// <returns>The provided value, which may be <c>null</c>, or <c>default</c>.</returns>
        public T? ValueOrDefault() => optional.Value is Set<T> set ? set.Value : default;

        /// <summary>One function per case, and a plain value back.</summary>
        /// <typeparam name="TOut">The type both functions return.</typeparam>
        /// <param name="set">Called with the provided value, which may be <c>null</c>.</param>
        /// <param name="unset">Called when nothing was provided.</param>
        /// <returns>What the function for the case returns.</returns>
        public TOut Match<TOut>(Func<T, TOut> set, Func<TOut> unset)
        {
            ArgumentNullException.ThrowIfNull(set);
            ArgumentNullException.ThrowIfNull(unset);
            return optional.Value is Set<T> provided ? set(provided.Value) : unset();
        }

        /// <summary>Does something with the provided value, which may be <c>null</c>; nothing when nothing was provided.</summary>
        /// <param name="action">The side effect, such as applying the value to an entity.</param>
        /// <returns>This optional, unchanged.</returns>
        public Optional<T> Tap(Action<T> action)
        {
            ArgumentNullException.ThrowIfNull(action);
            if (optional.Value is Set<T> set)
                action(set.Value);
            return optional;
        }

        /// <summary>Changes the provided value; an optional with nothing provided stays that way.</summary>
        /// <typeparam name="U">The type of the new value.</typeparam>
        /// <param name="map">Changes the value. It also gets <c>null</c> when null was provided.</param>
        /// <returns>The changed value, provided, or nothing provided.</returns>
        public Optional<U> Map<U>(Func<T, U> map)
        {
            ArgumentNullException.ThrowIfNull(map);
            return optional.Value is Set<T> set ? new Optional<U>(new Set<U>(map(set.Value))) : default;
        }

        /// <summary>
        /// Validates the provided value and turns it into a <typeparamref name="U"/>; when nothing was provided there is
        /// nothing to check, so the result is a success with nothing provided.
        /// </summary>
        /// <typeparam name="U">The type of the validated value.</typeparam>
        /// <param name="validate">Validates the provided value, which may be <c>null</c>; called only when a value was provided.</param>
        /// <returns>The validated value or nothing provided, or the error from <paramref name="validate"/>.</returns>
        /// <example>
        /// <code>
        /// Result&lt;Optional&lt;Email&gt;&gt; email = update.Email.Validate(Email.Parse);
        /// </code>
        /// </example>
        public Result<Optional<U>> Validate<U>(Func<T, Result<U>> validate)
        {
            ArgumentNullException.ThrowIfNull(validate);
            return optional.Value is Set<T> set ? validate(set.Value).Map(Provided) : NothingProvided<U>();
        }

        /// <summary>
        /// Checks the provided value with a rule that has no value of its own; when nothing was provided there is
        /// nothing to check.
        /// </summary>
        /// <param name="check">Checks the provided value, which may be <c>null</c>; called only when a value was provided.</param>
        /// <returns>This optional, or the error from <paramref name="check"/>.</returns>
        public Result<Optional<T>> Validate(Func<T, Result> check)
        {
            ArgumentNullException.ThrowIfNull(check);
            if (optional.Value is not Set<T> set)
                return NothingProvided<T>();
            return check(set.Value).Value switch
            {
                Ok => new Result<Optional<T>>(new Ok<Optional<T>>(optional)),
                Error error => new Result<Optional<T>>(error),
                _ => throw ResultInternal.Empty(),
            };
        }

        /// <summary>Like <c>Validate</c>, with an async check, such as a lookup in the database.</summary>
        /// <typeparam name="U">The type of the validated value.</typeparam>
        /// <param name="validate">Validates the provided value, which may be <c>null</c>; called and awaited only when a value was provided.</param>
        /// <returns>The validated value or nothing provided, or the error from <paramref name="validate"/>.</returns>
        public async Task<Result<Optional<U>>> ValidateAsync<U>(Func<T, Task<Result<U>>> validate)
        {
            ArgumentNullException.ThrowIfNull(validate);
            return optional.Value is Set<T> set
                ? (await validate(set.Value).ConfigureAwait(false)).Map(Provided)
                : NothingProvided<U>();
        }

        /// <summary>
        /// Like <c>Validate</c>, with an async rule that has no value of its own, such as "this email is not taken yet".
        /// When nothing was provided there is nothing to check.
        /// </summary>
        /// <param name="check">Checks the provided value, which may be <c>null</c>; called and awaited only when a value was provided.</param>
        /// <returns>This optional, or the error from <paramref name="check"/>.</returns>
        /// <example>
        /// <code>
        /// Result&lt;Optional&lt;string?&gt;&gt; email = await patch.Email.ValidateAsync(email => users.EnsureEmailFreeAsync(email));
        /// </code>
        /// </example>
        public async Task<Result<Optional<T>>> ValidateAsync(Func<T, Task<Result>> check)
        {
            ArgumentNullException.ThrowIfNull(check);
            if (optional.Value is not Set<T> set)
                return NothingProvided<T>();
            return (await check(set.Value).ConfigureAwait(false)).Value switch
            {
                Ok => new Result<Optional<T>>(new Ok<Optional<T>>(optional)),
                Error error => new Result<Optional<T>>(error),
                _ => throw ResultInternal.Empty(),
            };
        }

        /// <summary>Like <c>Ensure</c>, with an async rule; when nothing was provided there is nothing to check.</summary>
        /// <param name="predicate">The rule, for the provided value, which may be <c>null</c>; awaited only when a value was provided.</param>
        /// <param name="error">The error when the rule does not hold.</param>
        /// <returns>This optional, or <paramref name="error"/>.</returns>
        public async Task<Result<Optional<T>>> EnsureAsync(Func<T, Task<bool>> predicate, Error error)
        {
            ArgumentNullException.ThrowIfNull(predicate);
            ArgumentNullException.ThrowIfNull(error);
            return optional.Value is Set<T> set && !await predicate(set.Value).ConfigureAwait(false)
                ? new Result<Optional<T>>(error)
                : new Result<Optional<T>>(new Ok<Optional<T>>(optional));
        }

        /// <summary>Checks a rule on the provided value; when nothing was provided there is nothing to check.</summary>
        /// <param name="predicate">The rule, for the provided value, which may be <c>null</c>.</param>
        /// <param name="error">The error when the rule does not hold.</param>
        /// <returns>This optional, or <paramref name="error"/>.</returns>
        public Result<Optional<T>> Ensure(Func<T, bool> predicate, Error error)
        {
            ArgumentNullException.ThrowIfNull(predicate);
            ArgumentNullException.ThrowIfNull(error);
            return optional.Value is Set<T> set && !predicate(set.Value)
                ? new Result<Optional<T>>(error)
                : new Result<Optional<T>>(new Ok<Optional<T>>(optional));
        }

        /// <summary>Makes the value required: the provided value, or <paramref name="errorIfUnset"/> when nothing was provided.</summary>
        /// <param name="errorIfUnset">The error when nothing was provided, such as a <see cref="ValidationError"/> for the field.</param>
        /// <returns>The provided value, which may be <c>null</c>, or <paramref name="errorIfUnset"/>.</returns>
        public Result<T> ToResult(Error errorIfUnset)
        {
            ArgumentNullException.ThrowIfNull(errorIfUnset);
            return optional.Value is Set<T> set
                ? new Result<T>(new Ok<T>(set.Value))
                : new Result<T>(errorIfUnset);
        }
    }

    extension<T>(Optional<T?> optional) where T : class
    {
        /// <summary>
        /// Refuses a provided <c>null</c>, for a field that may be left out but not cleared. Nothing provided passes through.
        /// </summary>
        /// <param name="error">The error when <c>null</c> was provided.</param>
        /// <returns>The optional with a non-null value or nothing provided, or <paramref name="error"/>.</returns>
        public Result<Optional<T>> NotNull(Error error)
        {
            ArgumentNullException.ThrowIfNull(error);
            return optional.Value switch
            {
                Set<T?> { Value: { } value } => new Result<Optional<T>>(new Ok<Optional<T>>(new Optional<T>(new Set<T>(value)))),
                Set<T?> => new Result<Optional<T>>(error),
                _ => NothingProvided<T>(),
            };
        }

        /// <summary>Refuses a provided <c>null</c>, then validates the value: <c>NotNull</c> and <c>Validate</c> in one.</summary>
        /// <typeparam name="U">The type of the validated value.</typeparam>
        /// <param name="validate">Validates the provided value; never called with <c>null</c>.</param>
        /// <param name="nullError">The error when <c>null</c> was provided.</param>
        /// <returns>The validated value or nothing provided, or the first error.</returns>
        public Result<Optional<U>> Validate<U>(Func<T, Result<U>> validate, Error nullError)
        {
            ArgumentNullException.ThrowIfNull(validate);
            return optional.NotNull(nullError).Bind(checkedValue => checkedValue.Validate(validate));
        }

        /// <summary>Refuses a provided <c>null</c>, then validates the value with an async check: <c>NotNull</c> and <c>ValidateAsync</c> in one.</summary>
        /// <typeparam name="U">The type of the validated value.</typeparam>
        /// <param name="validate">Validates the provided value; never called with <c>null</c>, and awaited only when a value was provided.</param>
        /// <param name="nullError">The error when <c>null</c> was provided.</param>
        /// <returns>The validated value or nothing provided, or the first error.</returns>
        public Task<Result<Optional<U>>> ValidateAsync<U>(Func<T, Task<Result<U>>> validate, Error nullError)
        {
            ArgumentNullException.ThrowIfNull(validate);
            return optional.NotNull(nullError).BindAsync(checkedValue => checkedValue.ValidateAsync(validate));
        }
    }

    extension<T>(Optional<T?> optional) where T : struct
    {
        /// <summary>
        /// Refuses a provided <c>null</c>, for a field that may be left out but not cleared. Nothing provided passes through.
        /// </summary>
        /// <param name="error">The error when <c>null</c> was provided.</param>
        /// <returns>The optional with a value or nothing provided, or <paramref name="error"/>.</returns>
        public Result<Optional<T>> NotNull(Error error)
        {
            ArgumentNullException.ThrowIfNull(error);
            return optional.Value switch
            {
                Set<T?> { Value: { } value } => new Result<Optional<T>>(new Ok<Optional<T>>(new Optional<T>(new Set<T>(value)))),
                Set<T?> => new Result<Optional<T>>(error),
                _ => NothingProvided<T>(),
            };
        }

        /// <summary>Refuses a provided <c>null</c>, then validates the value: <c>NotNull</c> and <c>Validate</c> in one.</summary>
        /// <typeparam name="U">The type of the validated value.</typeparam>
        /// <param name="validate">Validates the provided value; never called with <c>null</c>.</param>
        /// <param name="nullError">The error when <c>null</c> was provided.</param>
        /// <returns>The validated value or nothing provided, or the first error.</returns>
        public Result<Optional<U>> Validate<U>(Func<T, Result<U>> validate, Error nullError)
        {
            ArgumentNullException.ThrowIfNull(validate);
            return optional.NotNull(nullError).Bind(checkedValue => checkedValue.Validate(validate));
        }

        /// <summary>Refuses a provided <c>null</c>, then validates the value with an async check: <c>NotNull</c> and <c>ValidateAsync</c> in one.</summary>
        /// <typeparam name="U">The type of the validated value.</typeparam>
        /// <param name="validate">Validates the provided value; never called with <c>null</c>, and awaited only when a value was provided.</param>
        /// <param name="nullError">The error when <c>null</c> was provided.</param>
        /// <returns>The validated value or nothing provided, or the first error.</returns>
        public Task<Result<Optional<U>>> ValidateAsync<U>(Func<T, Task<Result<U>>> validate, Error nullError)
        {
            ArgumentNullException.ThrowIfNull(validate);
            return optional.NotNull(nullError).BindAsync(checkedValue => checkedValue.ValidateAsync(validate));
        }
    }

    private static Optional<U> Provided<U>(U value) => new(new Set<U>(value));

    private static Result<Optional<U>> NothingProvided<U>() => new(new Ok<Optional<U>>(default));
}
