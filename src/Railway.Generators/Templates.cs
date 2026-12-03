namespace Railway.Generators;

/// <summary>
/// Method templates, filled per arity by <see cref="Arity.Fill"/>. Tokens: __SRC__ source type,
/// /__MG_U__/__MG_TOUT__ type parameter lists, __FN_*__ delegate types (__FN_ERR__ builds an
/// error from the value), __ACT__ action type,
/// __OKCASE__/__OKIS__ success patterns, __ARGS__ unpacked value, __CT__/__CV__ combined tuple.
/// </summary>
internal static class Templates
{
    // ---- Sync: Result source, sync function ----

    public static readonly string[] Sync =
    [
        """
            /// <summary>Changes the value when on the green track; for a step that cannot fail.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="map">Turns the value into the new value. For a step that can fail, use <c>Bind</c>.</param>
            /// <returns>The new value on the green track, or the same error on the red track.</returns>
            /// <example>
            /// <code>
            /// var email = FindUser(id).Map(user => user.Email);
            /// </code>
            /// </example>
            public Result<U> Map__MG_U__(__FN_U__ map)
            {
                ArgumentNullException.ThrowIfNull(map);
                return source.Value switch
                {
                    __OKCASE__ => new Result<U>(new Ok<U>(map(__ARGS__))),
                    Error error => new Result<U>(error),
                    _ => throw ResultInternal.Empty(),
                };
            }

        """,
        """
            /// <summary>Runs the next step that can fail itself, when on the green track.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            /// <example>
            /// <code>
            /// var email = FindUser(id).Bind(user => ValidateEmail(user.Email));
            /// </code>
            /// </example>
            public Result<U> Bind__MG_U__(__FN_RU__ bind)
            {
                ArgumentNullException.ThrowIfNull(bind);
                return source.Value switch
                {
                    __OKCASE__ => bind(__ARGS__),
                    Error error => new Result<U>(error),
                    _ => throw ResultInternal.Empty(),
                };
            }

        """,
        """
            /// <summary>Runs the next step that can fail and returns no value, when on the green track.</summary>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            public Result Bind(__FN_R__ bind)
            {
                ArgumentNullException.ThrowIfNull(bind);
                return source.Value switch
                {
                    __OKCASE__ => bind(__ARGS__),
                    Error error => new Result(error),
                    _ => throw ResultInternal.Empty(),
                };
            }

        """,
        """
            /// <summary>Does something with the value without changing it, when on the green track.</summary>
            /// <param name="tap">The side effect, such as logging or raising an event. It does not change the result.</param>
            /// <returns>This result, unchanged.</returns>
            public __SRC__ Tap(__ACT__ tap)
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is __OKIS__)
                    tap(__ARGS__);
                return source;
            }

        """,
        """
            /// <summary>Checks a rule, and goes to the red track with <paramref name="error"/> when it is not met.</summary>
            /// <param name="predicate">The rule the value must meet.</param>
            /// <param name="error">The error to switch to when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            /// <example>
            /// <code>
            /// var order = FindOrder(id).Ensure(order => !order.IsShipped, new BusinessRuleError("order.shipped"));
            /// </code>
            /// </example>
            public __SRC__ Ensure(__FN_BOOL__ predicate, Error error)
            {
                ArgumentNullException.ThrowIfNull(predicate);
                ArgumentNullException.ThrowIfNull(error);
                return source.Value is __OKIS__ && !predicate(__ARGS__) ? new __SRC__(error) : source;
            }

        """,
        """
            /// <summary>
            /// Checks a rule, and goes to the red track with the error <paramref name="error"/> builds from
            /// the value when it is not met. The error is only built when the rule fails.
            /// </summary>
            /// <param name="predicate">The rule the value must meet.</param>
            /// <param name="error">Builds the error from the value; called only when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            public __SRC__ Ensure(__FN_BOOL__ predicate, __FN_ERR__ error)
            {
                ArgumentNullException.ThrowIfNull(predicate);
                ArgumentNullException.ThrowIfNull(error);
                return source.Value is __OKIS__ && !predicate(__ARGS__) ? new __SRC__(error(__ARGS__)) : source;
            }

        """,
        """
            /// <summary>Leaves the railway: one function per track, and a plain value back.</summary>
            /// <typeparam name="TOut">The type both functions return.</typeparam>
            /// <param name="onOk">Turns the value into the outcome, on the green track. It is awaited.</param>
            /// <param name="onError">Turns the error into the outcome, on the red track.</param>
            /// <returns>The outcome of the function for the track the result is on.</returns>
            /// <example>
            /// <code>
            /// string text = FindUser(id).Match(user => user.Name, error => error.Message);
            /// </code>
            /// </example>
            public TOut Match__MG_TOUT__(__FN_TOUT__ onOk, Func<Error, TOut> onError)
            {
                ArgumentNullException.ThrowIfNull(onOk);
                ArgumentNullException.ThrowIfNull(onError);
                return source.Value switch
                {
                    __OKCASE__ => onOk(__ARGS__),
                    Error error => onError(error),
                    _ => throw ResultInternal.Empty(),
                };
            }

        """,
        """
            /// <summary>Leaves the railway for side effects only: one action per track, nothing back.</summary>
            /// <param name="onOk">Runs with the value on the green track.</param>
            /// <param name="onError">Runs with the error on the red track.</param>
            public void Switch(__ACT__ onOk, Action<Error> onError)
            {
                ArgumentNullException.ThrowIfNull(onOk);
                ArgumentNullException.ThrowIfNull(onError);
                switch (source.Value)
                {
                    case __OKCASE__:
                        onOk(__ARGS__);
                        break;
                    case Error error:
                        onError(error);
                        break;
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
    ];

    public const string Combine =
        """
            /// <summary>Adds a value based on the current one and keeps both; sequential, stops at the first error.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="combine">The next step, given the current value. Its value is added to the tuple.</param>
            /// <returns>The current value or values and the new one as one tuple, or the first error.</returns>
            /// <example>
            /// <code>
            /// var profile = FindUser(id)
            ///     .Combine(user => FindAddress(user.Id))
            ///     .Map((user, address) => new Profile(user, address));
            /// </code>
            /// </example>
            public Result<__CT__> Combine__MG_U__(__FN_RU__ combine)
            {
                ArgumentNullException.ThrowIfNull(combine);
                switch (source.Value)
                {
                    case __OKCASE__:
                        return combine(__ARGS__).Value switch
                        {
                            Ok<U> next => new Result<__CT__>(new Ok<__CT__>(__CV__)),
                            Error nextError => new Result<__CT__>(nextError),
                            _ => throw ResultInternal.Empty(),
                        };
                    case Error error:
                        return new Result<__CT__>(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """;

    public const string ValueOrThrow =
        """
            /// <summary>
            /// Leaves the railway with the value, or throws a <see cref="ResultException"/> that keeps the error,
            /// for places where failure is a bug, such as startup code or tests. Never for a normal failure: use
            /// <c>Match</c>, <c>ValueOr</c> or <c>Recover</c> there. For your own exception: <c>ValueOr(e => throw …)</c>.
            /// </summary>
            /// <param name="reason">Why the result cannot fail; it leads the exception message.</param>
            public T1 ValueOrThrow(string? reason = null) => source.Value switch
            {
                Ok<T1> ok => ok.Value,
                Error error => throw new ResultException(error, reason),
                _ => throw ResultInternal.Empty(),
            };

        """;

    public const string ThrowIfError =
        """
            /// <summary>
            /// Throws a <see cref="ResultException"/> that keeps the error, when on the red track, for places
            /// where failure is a bug, such as startup code or tests.
            /// </summary>
            /// <param name="reason">Why the result cannot fail; it leads the exception message.</param>
            public void ThrowIfError(string? reason = null)
            {
                switch (source.Value)
                {
                    case Ok:
                        return;
                    case Error error:
                        throw new ResultException(error, reason);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """;

    public const string ValueOr =
        """
            /// <summary>Leaves the railway with the value, or <paramref name="fallback"/> when on the red track.</summary>
            /// <param name="fallback">The value to use on the red track.</param>
            /// <returns>The value, or the fallback.</returns>
            public T1 ValueOr(T1 fallback) => source.Value switch
            {
                Ok<T1> ok => ok.Value,
                Error => fallback,
                _ => throw ResultInternal.Empty(),
            };

            /// <summary>
            /// Leaves the railway with the value, or the fallback <paramref name="fallback"/> builds from the
            /// error when on the red track. The fallback is only built when it is needed.
            /// </summary>
            /// <param name="fallback">Builds the value to use from the error; called only on the red track.</param>
            /// <returns>The value, or the fallback.</returns>
            public T1 ValueOr(Func<Error, T1> fallback)
            {
                ArgumentNullException.ThrowIfNull(fallback);
                return source.Value switch
                {
                    Ok<T1> ok => ok.Value,
                    Error error => fallback(error),
                    _ => throw ResultInternal.Empty(),
                };
            }

            /// <summary>
            /// Leaves the railway with the value, or the type's default on the red track: <c>null</c> for a class,
            /// <c>0</c> for an <c>int</c>. <c>ValueOr(null)</c> does not compile, because <c>null</c> also fits the
            /// overload that takes a function; this is the way to say it.
            /// </summary>
            /// <returns>The value, or <c>default</c>.</returns>
            public T1? ValueOrDefault() => source.Value switch
            {
                Ok<T1> ok => ok.Value,
                Error => default,
                _ => throw ResultInternal.Empty(),
            };

        """;

    public const string Check =
        """
            /// <summary>
            /// Runs a step that can fail and keeps the current value, when on the green track: the chain
            /// continues with the same value, or switches to the red track with the step's error. Where
            /// <c>Ensure</c> checks a rule (a <see cref="bool"/>), <c>Check</c> runs a step (a <see cref="Result"/>).
            /// </summary>
            /// <param name="check">The step, such as a save, a reservation or an authorization.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            /// <example>
            /// <code>
            /// var order = FindOrder(id)
            ///     .Check(order => inventory.Reserve(order))   // returns a Result
            ///     .Map(order => new OrderDto(order));         // still the order
            /// </code>
            /// </example>
            public __SRC__ Check(__FN_R__ check)
            {
                ArgumentNullException.ThrowIfNull(check);
                return source.Value switch
                {
                    __OKCASE__ => check(__ARGS__).Value switch
                    {
                        Ok => source,
                        Error error => new __SRC__(error),
                        _ => throw ResultInternal.Empty(),
                    },
                    Error => source,
                    _ => throw ResultInternal.Empty(),
                };
            }

            /// <summary>
            /// Runs a step that can fail and keeps the current value, ignoring the step's own value: the chain
            /// continues with the same value, or switches to the red track with the step's error.
            /// </summary>
            /// <typeparam name="U">The step's value, which is not kept.</typeparam>
            /// <param name="check">The step, such as a call whose answer you do not need.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            public __SRC__ Check__MG_U__(__FN_RU__ check)
            {
                ArgumentNullException.ThrowIfNull(check);
                return source.Value switch
                {
                    __OKCASE__ => check(__ARGS__).Value switch
                    {
                        Ok<U> => source,
                        Error error => new __SRC__(error),
                        _ => throw ResultInternal.Empty(),
                    },
                    Error => source,
                    _ => throw ResultInternal.Empty(),
                };
            }

        """;

    public const string CheckAsync =
        """
            /// <summary>Runs an async step that can fail and keeps the current value, when on the green track.</summary>
            /// <param name="check">The step, such as a save, a reservation or an authorization. It is awaited.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            public async Task<__SRC__> CheckAsync(__FN_TR__ check)
            {
                ArgumentNullException.ThrowIfNull(check);
                switch (source.Value)
                {
                    case __OKCASE__:
                        var outcome = await check(__ARGS__).ConfigureAwait(false);
                        return outcome.Value switch
                        {
                            Ok => source,
                            Error error => new __SRC__(error),
                            _ => throw ResultInternal.Empty(),
                        };
                    case Error:
                        return source;
                    default:
                        throw ResultInternal.Empty();
                }
            }

            /// <summary>Runs an async step that can fail and keeps the current value, ignoring the step's own value.</summary>
            /// <typeparam name="U">The step's value, which is not kept.</typeparam>
            /// <param name="check">The step, such as a call whose answer you do not need. It is awaited.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            public async Task<__SRC__> CheckAsync__MG_U__(__FN_TRU__ check)
            {
                ArgumentNullException.ThrowIfNull(check);
                switch (source.Value)
                {
                    case __OKCASE__:
                        var outcome = await check(__ARGS__).ConfigureAwait(false);
                        return outcome.Value switch
                        {
                            Ok<U> => source,
                            Error error => new __SRC__(error),
                            _ => throw ResultInternal.Empty(),
                        };
                    case Error:
                        return source;
                    default:
                        throw ResultInternal.Empty();
                }
            }

            /// <summary>Runs a step that can fail and returns a <see cref="ValueTask{TResult}"/>, and keeps the current value, when on the green track.</summary>
            /// <param name="check">The step, such as a save, a reservation or an authorization. It is awaited once.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<__SRC__> CheckAsync(__FN_VTR__ check)
            {
                ArgumentNullException.ThrowIfNull(check);
                switch (source.Value)
                {
                    case __OKCASE__:
                        var outcome = await check(__ARGS__).ConfigureAwait(false);
                        return outcome.Value switch
                        {
                            Ok => source,
                            Error error => new __SRC__(error),
                            _ => throw ResultInternal.Empty(),
                        };
                    case Error:
                        return source;
                    default:
                        throw ResultInternal.Empty();
                }
            }

            /// <summary>Runs a step that can fail and returns a <see cref="ValueTask{TResult}"/>, and keeps the current value, ignoring the step's own value.</summary>
            /// <typeparam name="U">The step's value, which is not kept.</typeparam>
            /// <param name="check">The step, such as a call whose answer you do not need. It is awaited once.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<__SRC__> CheckAsync__MG_U__(__FN_VTRU__ check)
            {
                ArgumentNullException.ThrowIfNull(check);
                switch (source.Value)
                {
                    case __OKCASE__:
                        var outcome = await check(__ARGS__).ConfigureAwait(false);
                        return outcome.Value switch
                        {
                            Ok<U> => source,
                            Error error => new __SRC__(error),
                            _ => throw ResultInternal.Empty(),
                        };
                    case Error:
                        return source;
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """;

    public const string MapError =
        """
            /// <summary>Changes the error, when on the red track.</summary>
            /// <param name="map">Turns the error into another error.</param>
            /// <returns>This result with the new error, or unchanged on the green track.</returns>
            public __SRC__ MapError(Func<Error, Error> map)
            {
                ArgumentNullException.ThrowIfNull(map);
                return source.Value is Error error ? new __SRC__(map(error)) : source;
            }

            /// <summary>
            /// Changes the error only when it is a <typeparamref name="TError"/>; every other error passes through
            /// unchanged. Name the type on the lambda parameter: <c>MapError((DbUpdateError e) => new ConflictError())</c>.
            /// </summary>
            /// <typeparam name="TError">The error type to change, including its subclasses.</typeparam>
            /// <param name="map">Turns a <typeparamref name="TError"/> into another error.</param>
            /// <returns>This result with the new error, or unchanged on the green track or when the error does not match.</returns>
            public __SRC__ MapError<TError>(Func<TError, Error> map) where TError : Error
            {
                ArgumentNullException.ThrowIfNull(map);
                return source.Value is TError error ? new __SRC__(map(error)) : source;
            }

        """;

    public const string TapError =
        """
            /// <summary>Does something with the error without changing it, such as logging, when on the red track.</summary>
            /// <param name="tap">The side effect for the error, such as logging it.</param>
            /// <returns>This result, unchanged.</returns>
            public __SRC__ TapError(Action<Error> tap)
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is Error error)
                    tap(error);
                return source;
            }

            /// <summary>
            /// Does something with the error only when it is a <typeparamref name="TError"/>, such as logging only
            /// unexpected errors: <c>TapError((UnexpectedError e) => …)</c>.
            /// </summary>
            /// <typeparam name="TError">The error type to act on, including its subclasses.</typeparam>
            /// <param name="tap">The side effect for a <typeparamref name="TError"/>.</param>
            /// <returns>This result, unchanged.</returns>
            public __SRC__ TapError<TError>(Action<TError> tap) where TError : Error
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is TError error)
                    tap(error);
                return source;
            }

        """;

    public const string Recover =
        """
            /// <summary>
            /// Gets back to the green track, when on the red track: <paramref name="recover"/> gets the error and
            /// returns a new result, such as a fallback value, or another error when it cannot recover.
            /// </summary>
            /// <param name="recover">Turns the error into a new result: usually a value back on the green track, or another error.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            public __SRC__ Recover(Func<Error, __SRC__> recover)
            {
                ArgumentNullException.ThrowIfNull(recover);
                return source.Value is Error error ? recover(error) : source;
            }

            /// <summary>
            /// Gets back to the green track only from a <typeparamref name="TError"/>, such as a
            /// <see cref="NotFoundError"/>; every other error stays on the red track. Name the type on the
            /// lambda parameter, <c>Recover((NotFoundError e) => …)</c>: an explicit <c>Recover&lt;NotFoundError&gt;</c>
            /// would also need the value type, a C# rule for extension methods.
            /// </summary>
            /// <typeparam name="TError">The error type to recover from, including its subclasses.</typeparam>
            /// <param name="recover">Turns a <typeparamref name="TError"/> into a new result, usually a value back on the green track. Other errors pass through unchanged.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            /// <example>
            /// <code>
            /// var settings = LoadSettings(userId).Recover((NotFoundError _) => Settings.Default);
            /// </code>
            /// </example>
            public __SRC__ Recover<TError>(Func<TError, __SRC__> recover) where TError : Error
            {
                ArgumentNullException.ThrowIfNull(recover);
                return source.Value is TError error ? recover(error) : source;
            }

        """;

    public const string RecoverAsync =
        """
            /// <summary>Gets back to the green track with an async function, when on the red track.</summary>
            /// <param name="recover">Turns the error into a new result: usually a value back on the green track, or another error. It is awaited.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            public async Task<__SRC__> RecoverAsync(Func<Error, Task<__SRC__>> recover)
            {
                ArgumentNullException.ThrowIfNull(recover);
                return source.Value is Error error ? await recover(error).ConfigureAwait(false) : source;
            }

            /// <summary>Gets back to the green track with an async function, only from a <typeparamref name="TError"/>: <c>RecoverAsync((NotFoundError e) => …)</c>.</summary>
            /// <typeparam name="TError">The error type to recover from, including its subclasses.</typeparam>
            /// <param name="recover">Turns a <typeparamref name="TError"/> into a new result, usually a value back on the green track. Other errors pass through unchanged. It is awaited.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            public async Task<__SRC__> RecoverAsync<TError>(Func<TError, Task<__SRC__>> recover) where TError : Error
            {
                ArgumentNullException.ThrowIfNull(recover);
                return source.Value is TError error ? await recover(error).ConfigureAwait(false) : source;
            }

        """;

    public const string TapErrorAsync =
        """
            /// <summary>Does something async with the error without changing it, when on the red track.</summary>
            /// <param name="tap">The side effect for the error, such as logging it. It is awaited.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapErrorAsync(Func<Error, Task> tap)
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is Error error)
                    await tap(error).ConfigureAwait(false);
                return source;
            }

            /// <summary>Does something async with the error only when it is a <typeparamref name="TError"/>: <c>TapErrorAsync((UnexpectedError e) => …)</c>.</summary>
            /// <typeparam name="TError">The error type to act on, including its subclasses.</typeparam>
            /// <param name="tap">The side effect for a <typeparamref name="TError"/>. It is awaited.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapErrorAsync<TError>(Func<TError, Task> tap) where TError : Error
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is TError error)
                    await tap(error).ConfigureAwait(false);
                return source;
            }

        """;

    public const string WithoutValue =
        """
            /// <summary>Drops the value and keeps only success or failure.</summary>
            /// <returns><c>Result.Success</c> on the green track, or the same error.</returns>
            public Result WithoutValue() => source.Value switch
            {
                Ok<T1> => Result.Success,
                Error error => new Result(error),
                _ => throw ResultInternal.Empty(),
            };

        """;

    // ---- Async: Result source, async function ----

    public static readonly string[] Async =
    [
        """
            /// <summary>Changes the value with an async function, when on the green track.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="map">Turns the value into the new value. For a step that can fail, use <c>Bind</c>. It is awaited.</param>
            /// <returns>The new value on the green track, or the same error on the red track.</returns>
            public async Task<Result<U>> MapAsync__MG_U__(__FN_TU__ map)
            {
                ArgumentNullException.ThrowIfNull(map);
                switch (source.Value)
                {
                    case __OKCASE__:
                        return new Result<U>(new Ok<U>(await map(__ARGS__).ConfigureAwait(false)));
                    case Error error:
                        return new Result<U>(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
        """
            /// <summary>Runs the next async step that can fail itself, when on the green track.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            public async Task<Result<U>> BindAsync__MG_U__(__FN_TRU__ bind)
            {
                ArgumentNullException.ThrowIfNull(bind);
                switch (source.Value)
                {
                    case __OKCASE__:
                        return await bind(__ARGS__).ConfigureAwait(false);
                    case Error error:
                        return new Result<U>(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
        """
            /// <summary>Runs the next async step that can fail and returns no value, when on the green track.</summary>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            public async Task<Result> BindAsync(__FN_TR__ bind)
            {
                ArgumentNullException.ThrowIfNull(bind);
                switch (source.Value)
                {
                    case __OKCASE__:
                        return await bind(__ARGS__).ConfigureAwait(false);
                    case Error error:
                        return new Result(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
        """
            /// <summary>
            /// Runs the next step that can fail itself and returns a <see cref="ValueTask{TResult}"/>, when on the
            /// green track: for APIs such as a cache lookup that often finish without waiting.
            /// </summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited once.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<Result<U>> BindAsync__MG_U__(__FN_VTRU__ bind)
            {
                ArgumentNullException.ThrowIfNull(bind);
                switch (source.Value)
                {
                    case __OKCASE__:
                        return await bind(__ARGS__).ConfigureAwait(false);
                    case Error error:
                        return new Result<U>(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
        """
            /// <summary>Runs the next step that can fail, returns no value and returns a <see cref="ValueTask{TResult}"/>, when on the green track.</summary>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited once.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<Result> BindAsync(__FN_VTR__ bind)
            {
                ArgumentNullException.ThrowIfNull(bind);
                switch (source.Value)
                {
                    case __OKCASE__:
                        return await bind(__ARGS__).ConfigureAwait(false);
                    case Error error:
                        return new Result(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
        """
            /// <summary>Does something async with the value without changing it, when on the green track.</summary>
            /// <param name="tap">The side effect, such as logging or raising an event. It does not change the result. It is awaited.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapAsync(__FN_T__ tap)
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is __OKIS__)
                    await tap(__ARGS__).ConfigureAwait(false);
                return source;
            }

        """,
        """
            /// <summary>Checks an async rule, and goes to the red track with <paramref name="error"/> when it is not met.</summary>
            /// <param name="predicate">The rule the value must meet. It is awaited.</param>
            /// <param name="error">The error to switch to when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            public async Task<__SRC__> EnsureAsync(__FN_TBOOL__ predicate, Error error)
            {
                ArgumentNullException.ThrowIfNull(predicate);
                ArgumentNullException.ThrowIfNull(error);
                if (source.Value is __OKIS__ && !await predicate(__ARGS__).ConfigureAwait(false))
                    return new __SRC__(error);
                return source;
            }

        """,
        """
            /// <summary>
            /// Checks an async rule, and goes to the red track with the error <paramref name="error"/> builds
            /// from the value when it is not met. The error is only built when the rule fails.
            /// </summary>
            /// <param name="predicate">The rule the value must meet. It is awaited.</param>
            /// <param name="error">Builds the error from the value; called only when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            public async Task<__SRC__> EnsureAsync(__FN_TBOOL__ predicate, __FN_ERR__ error)
            {
                ArgumentNullException.ThrowIfNull(predicate);
                ArgumentNullException.ThrowIfNull(error);
                if (source.Value is __OKIS__ && !await predicate(__ARGS__).ConfigureAwait(false))
                    return new __SRC__(error(__ARGS__));
                return source;
            }

        """,
        """
            /// <summary>Leaves the railway with async functions for each track.</summary>
            /// <typeparam name="TOut">The type both functions return.</typeparam>
            /// <param name="onOk">Turns the value into the outcome, on the green track. It is awaited.</param>
            /// <param name="onError">Turns the error into the outcome, on the red track. It is awaited.</param>
            /// <returns>The outcome of the function for the track the result is on.</returns>
            public async Task<TOut> MatchAsync__MG_TOUT__(__FN_TTOUT__ onOk, Func<Error, Task<TOut>> onError)
            {
                ArgumentNullException.ThrowIfNull(onOk);
                ArgumentNullException.ThrowIfNull(onError);
                switch (source.Value)
                {
                    case __OKCASE__:
                        return await onOk(__ARGS__).ConfigureAwait(false);
                    case Error error:
                        return await onError(error).ConfigureAwait(false);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
        """
            /// <summary>Leaves the railway for side effects only, with an async action per track.</summary>
            /// <param name="onOk">Runs with the value on the green track. It is awaited.</param>
            /// <param name="onError">Runs with the error on the red track. It is awaited.</param>
            /// <returns>A task that completes when the action for the track has run.</returns>
            public async Task SwitchAsync(__FN_T__ onOk, Func<Error, Task> onError)
            {
                ArgumentNullException.ThrowIfNull(onOk);
                ArgumentNullException.ThrowIfNull(onError);
                switch (source.Value)
                {
                    case __OKCASE__:
                        await onOk(__ARGS__).ConfigureAwait(false);
                        break;
                    case Error error:
                        await onError(error).ConfigureAwait(false);
                        break;
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """,
    ];

    public const string CombineAsync =
        """
            /// <summary>Adds a value from an async step and keeps both; sequential, stops at the first error.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="combine">The next step, given the current value. Its value is added to the tuple. It is awaited.</param>
            /// <returns>The current value or values and the new one as one tuple, or the first error.</returns>
            public async Task<Result<__CT__>> CombineAsync__MG_U__(__FN_TRU__ combine)
            {
                ArgumentNullException.ThrowIfNull(combine);
                switch (source.Value)
                {
                    case __OKCASE__:
                        var nextResult = await combine(__ARGS__).ConfigureAwait(false);
                        return nextResult.Value switch
                        {
                            Ok<U> next => new Result<__CT__>(new Ok<__CT__>(__CV__)),
                            Error nextError => new Result<__CT__>(nextError),
                            _ => throw ResultInternal.Empty(),
                        };
                    case Error error:
                        return new Result<__CT__>(error);
                    default:
                        throw ResultInternal.Empty();
                }
            }

        """;

    // ---- Task source, sync function ----

    public static readonly string[] TaskSync =
    [
        """
            /// <summary>Changes the value when on the green track; for a step that cannot fail. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="map">Turns the value into the new value. For a step that can fail, use <c>Bind</c>.</param>
            /// <returns>The new value on the green track, or the same error on the red track.</returns>
            public async Task<Result<U>> Map__MG_U__(__FN_U__ map) =>
                (await source.ConfigureAwait(false)).Map(map);

        """,
        """
            /// <summary>Runs the next step that can fail itself, when on the green track. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            public async Task<Result<U>> Bind__MG_U__(__FN_RU__ bind) =>
                (await source.ConfigureAwait(false)).Bind(bind);

        """,
        """
            /// <summary>Runs the next step that can fail and returns no value. Works on an async chain: awaits it first.</summary>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            public async Task<Result> Bind(__FN_R__ bind) =>
                (await source.ConfigureAwait(false)).Bind(bind);

        """,
        """
            /// <summary>Does something with the value without changing it, when on the green track. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="tap">The side effect, such as logging or raising an event. It does not change the result.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> Tap(__ACT__ tap) =>
                (await source.ConfigureAwait(false)).Tap(tap);

        """,
        """
            /// <summary>Checks a rule, and goes to the red track with <paramref name="error"/> when it is not met. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="predicate">The rule the value must meet.</param>
            /// <param name="error">The error to switch to when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            public async Task<__SRC__> Ensure(__FN_BOOL__ predicate, Error error) =>
                (await source.ConfigureAwait(false)).Ensure(predicate, error);

        """,
        """
            /// <summary>Checks a rule, and goes to the red track with an error built from the value when it is not met. Works on an async chain: awaits it first.</summary>
            /// <param name="predicate">The rule the value must meet.</param>
            /// <param name="error">Builds the error from the value; called only when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            public async Task<__SRC__> Ensure(__FN_BOOL__ predicate, __FN_ERR__ error) =>
                (await source.ConfigureAwait(false)).Ensure(predicate, error);

        """,
        """
            /// <summary>Leaves the railway: one function per track, and a plain value back. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="TOut">The type both functions return.</typeparam>
            /// <param name="onOk">Turns the value into the outcome, on the green track. It is awaited.</param>
            /// <param name="onError">Turns the error into the outcome, on the red track.</param>
            /// <returns>The outcome of the function for the track the result is on.</returns>
            public async Task<TOut> Match__MG_TOUT__(__FN_TOUT__ onOk, Func<Error, TOut> onError) =>
                (await source.ConfigureAwait(false)).Match(onOk, onError);

        """,
        """
            /// <summary>Leaves the railway for side effects only: one action per track, nothing back. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="onOk">Runs with the value on the green track.</param>
            /// <param name="onError">Runs with the error on the red track.</param>
            /// <returns>A task that completes when the action for the track has run.</returns>
            public async Task Switch(__ACT__ onOk, Action<Error> onError) =>
                (await source.ConfigureAwait(false)).Switch(onOk, onError);

        """,
    ];

    public const string TaskCombine =
        """
            /// <summary>Adds a value based on the current one and keeps both; sequential, stops at the first error. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="combine">The next step, given the current value. Its value is added to the tuple.</param>
            /// <returns>The current value or values and the new one as one tuple, or the first error.</returns>
            public async Task<Result<__CT__>> Combine__MG_U__(__FN_RU__ combine) =>
                (await source.ConfigureAwait(false)).Combine(combine);

        """;

    public const string TaskCheck =
        """
            /// <summary>Runs a step that can fail and keeps the current value. Works on an async chain: awaits it first.</summary>
            /// <param name="check">The step, such as a save, a reservation or an authorization.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            public async Task<__SRC__> Check(__FN_R__ check) =>
                (await source.ConfigureAwait(false)).Check(check);

            /// <summary>Runs a step that can fail and keeps the current value, ignoring the step's own value. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="U">The step's value, which is not kept.</typeparam>
            /// <param name="check">The step, such as a call whose answer you do not need.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            public async Task<__SRC__> Check__MG_U__(__FN_RU__ check) =>
                (await source.ConfigureAwait(false)).Check(check);

        """;

    public const string TaskCheckAsync =
        """
            /// <summary>Runs an async step that can fail and keeps the current value. Works on an async chain: awaits it first.</summary>
            /// <param name="check">The step, such as a save, a reservation or an authorization. It is awaited.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            public async Task<__SRC__> CheckAsync(__FN_TR__ check) =>
                await (await source.ConfigureAwait(false)).CheckAsync(check).ConfigureAwait(false);

            /// <summary>Runs an async step that can fail and keeps the current value, ignoring the step's own value. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="U">The step's value, which is not kept.</typeparam>
            /// <param name="check">The step, such as a call whose answer you do not need. It is awaited.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            public async Task<__SRC__> CheckAsync__MG_U__(__FN_TRU__ check) =>
                await (await source.ConfigureAwait(false)).CheckAsync(check).ConfigureAwait(false);

            /// <summary>Runs a step that can fail and returns a <see cref="ValueTask{TResult}"/>, and keeps the current value. Works on an async chain: awaits it first.</summary>
            /// <param name="check">The step, such as a save, a reservation or an authorization. It is awaited once.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<__SRC__> CheckAsync(__FN_VTR__ check) =>
                await (await source.ConfigureAwait(false)).CheckAsync(check).ConfigureAwait(false);

            /// <summary>Runs a step that can fail and returns a <see cref="ValueTask{TResult}"/>, and keeps the current value, ignoring the step's own value. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="U">The step's value, which is not kept.</typeparam>
            /// <param name="check">The step, such as a call whose answer you do not need. It is awaited once.</param>
            /// <returns>This result when the step succeeds, or the step's error.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<__SRC__> CheckAsync__MG_U__(__FN_VTRU__ check) =>
                await (await source.ConfigureAwait(false)).CheckAsync(check).ConfigureAwait(false);

        """;

    public const string TaskMapError =
        """
            /// <summary>Changes the error, when on the red track. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="map">Turns the error into another error.</param>
            /// <returns>This result with the new error, or unchanged on the green track.</returns>
            public async Task<__SRC__> MapError(Func<Error, Error> map) =>
                (await source.ConfigureAwait(false)).MapError(map);

            /// <summary>Changes the error only when it is a <typeparamref name="TError"/>. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="TError">The error type to change, including its subclasses.</typeparam>
            /// <param name="map">Turns a <typeparamref name="TError"/> into another error.</param>
            /// <returns>This result with the new error, or unchanged on the green track or when the error does not match.</returns>
            public async Task<__SRC__> MapError<TError>(Func<TError, Error> map) where TError : Error =>
                (await source.ConfigureAwait(false)).MapError(map);

        """;

    public const string TaskTapError =
        """
            /// <summary>Does something with the error without changing it, such as logging, when on the red track. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="tap">The side effect for the error, such as logging it.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapError(Action<Error> tap) =>
                (await source.ConfigureAwait(false)).TapError(tap);

            /// <summary>Does something with the error only when it is a <typeparamref name="TError"/>. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="TError">The error type to act on, including its subclasses.</typeparam>
            /// <param name="tap">The side effect for a <typeparamref name="TError"/>.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapError<TError>(Action<TError> tap) where TError : Error =>
                (await source.ConfigureAwait(false)).TapError(tap);

        """;

    public const string TaskRecover =
        """
            /// <summary>Gets back from the red track: turns the error into a new result. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="recover">Turns the error into a new result: usually a value back on the green track, or another error.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            public async Task<__SRC__> Recover(Func<Error, __SRC__> recover) =>
                (await source.ConfigureAwait(false)).Recover(recover);

            /// <summary>Gets back from the red track, only from a <typeparamref name="TError"/>. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="TError">The error type to recover from, including its subclasses.</typeparam>
            /// <param name="recover">Turns a <typeparamref name="TError"/> into a new result, usually a value back on the green track. Other errors pass through unchanged.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            public async Task<__SRC__> Recover<TError>(Func<TError, __SRC__> recover) where TError : Error =>
                (await source.ConfigureAwait(false)).Recover(recover);

        """;

    public const string TaskRecoverAsync =
        """
            /// <summary>Gets back from the red track: turns the error into a new result, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="recover">Turns the error into a new result: usually a value back on the green track, or another error. It is awaited.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            public async Task<__SRC__> RecoverAsync(Func<Error, Task<__SRC__>> recover) =>
                await (await source.ConfigureAwait(false)).RecoverAsync(recover).ConfigureAwait(false);

            /// <summary>Gets back from the red track, only from a <typeparamref name="TError"/>, with an async function. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="TError">The error type to recover from, including its subclasses.</typeparam>
            /// <param name="recover">Turns a <typeparamref name="TError"/> into a new result, usually a value back on the green track. Other errors pass through unchanged. It is awaited.</param>
            /// <returns>The result of <paramref name="recover"/>, or this result unchanged when it is on the green track or the error does not match.</returns>
            public async Task<__SRC__> RecoverAsync<TError>(Func<TError, Task<__SRC__>> recover) where TError : Error =>
                await (await source.ConfigureAwait(false)).RecoverAsync(recover).ConfigureAwait(false);

        """;

    public const string TaskTapErrorAsync =
        """
            /// <summary>Does something with the error without changing it, such as logging, when on the red track, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="tap">The side effect for the error, such as logging it. It is awaited.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapErrorAsync(Func<Error, Task> tap) =>
                await (await source.ConfigureAwait(false)).TapErrorAsync(tap).ConfigureAwait(false);

            /// <summary>Does something async with the error only when it is a <typeparamref name="TError"/>. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="TError">The error type to act on, including its subclasses.</typeparam>
            /// <param name="tap">The side effect for a <typeparamref name="TError"/>. It is awaited.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapErrorAsync<TError>(Func<TError, Task> tap) where TError : Error =>
                await (await source.ConfigureAwait(false)).TapErrorAsync(tap).ConfigureAwait(false);

        """;

    public const string TaskWithoutValue =
        """
            /// <summary>Drops the value and keeps only success or failure. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <returns><c>Result.Success</c> on the green track, or the same error.</returns>
            public async Task<Result> WithoutValue() =>
                (await source.ConfigureAwait(false)).WithoutValue();

        """;

    public const string TaskValueOrThrow =
        """
            /// <summary>Leaves the railway with the value, or throws a <see cref="ResultException"/> where a failure is a bug. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="reason">Why the result should not have failed; it leads the exception message.</param>
            /// <returns>The value.</returns>
            /// <exception cref="ResultException">The result is on the red track.</exception>
            public async Task<T1> ValueOrThrow(string? reason = null) =>
                (await source.ConfigureAwait(false)).ValueOrThrow(reason);

        """;

    public const string TaskThrowIfError =
        """
            /// <summary>Throws a <see cref="ResultException"/> when on the red track, for places where a failure is a bug. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="reason">Why the result should not have failed; it leads the exception message.</param>
            /// <returns>A task that completes when the check has run.</returns>
            /// <exception cref="ResultException">The result is on the red track.</exception>
            public async Task ThrowIfError(string? reason = null) =>
                (await source.ConfigureAwait(false)).ThrowIfError(reason);

        """;

    public const string TaskValueOr =
        """
            /// <summary>Leaves the railway with the value, or a fallback when on the red track. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="fallback">The value to use on the red track.</param>
            /// <returns>The value, or the fallback.</returns>
            public async Task<T1> ValueOr(T1 fallback) =>
                (await source.ConfigureAwait(false)).ValueOr(fallback);

            /// <summary>Leaves the railway with the value, or a fallback built from the error. Works on an async chain: awaits it first.</summary>
            /// <param name="fallback">Builds the value to use from the error; called only on the red track.</param>
            /// <returns>The value, or the fallback.</returns>
            public async Task<T1> ValueOr(Func<Error, T1> fallback) =>
                (await source.ConfigureAwait(false)).ValueOr(fallback);

            /// <summary>Leaves the railway with the value, or the type's default on the red track. Works on an async chain: awaits it first.</summary>
            /// <returns>The value, or <c>default</c>.</returns>
            public async Task<T1?> ValueOrDefault() =>
                (await source.ConfigureAwait(false)).ValueOrDefault();

        """;

    // ---- Task source, async function ----

    public static readonly string[] TaskAsync =
    [
        """
            /// <summary>Changes the value when on the green track; for a step that cannot fail, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="map">Turns the value into the new value. For a step that can fail, use <c>Bind</c>. It is awaited.</param>
            /// <returns>The new value on the green track, or the same error on the red track.</returns>
            public async Task<Result<U>> MapAsync__MG_U__(__FN_TU__ map) =>
                await (await source.ConfigureAwait(false)).MapAsync(map).ConfigureAwait(false);

        """,
        """
            /// <summary>Runs the next step that can fail itself, when on the green track, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            public async Task<Result<U>> BindAsync__MG_U__(__FN_TRU__ bind) =>
                await (await source.ConfigureAwait(false)).BindAsync(bind).ConfigureAwait(false);

        """,
        """
            /// <summary>Runs the next step that can fail and returns no value, with an async function. Works on an async chain: awaits it first.</summary>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            public async Task<Result> BindAsync(__FN_TR__ bind) =>
                await (await source.ConfigureAwait(false)).BindAsync(bind).ConfigureAwait(false);

        """,
        """
            /// <summary>Runs the next step that can fail itself and returns a <see cref="ValueTask{TResult}"/>. Works on an async chain: awaits it first.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited once.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<Result<U>> BindAsync__MG_U__(__FN_VTRU__ bind) =>
                await (await source.ConfigureAwait(false)).BindAsync(bind).ConfigureAwait(false);

        """,
        """
            /// <summary>Runs the next step that can fail, returns no value and returns a <see cref="ValueTask{TResult}"/>. Works on an async chain: awaits it first.</summary>
            /// <param name="bind">The next step. It runs only on the green track, and its result, green or red, becomes the result. It is awaited once.</param>
            /// <returns>The result of <paramref name="bind"/>, or the same error when already on the red track.</returns>
            [global::System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
            public async Task<Result> BindAsync(__FN_VTR__ bind) =>
                await (await source.ConfigureAwait(false)).BindAsync(bind).ConfigureAwait(false);

        """,
        """
            /// <summary>Does something with the value without changing it, when on the green track, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="tap">The side effect, such as logging or raising an event. It does not change the result. It is awaited.</param>
            /// <returns>This result, unchanged.</returns>
            public async Task<__SRC__> TapAsync(__FN_T__ tap) =>
                await (await source.ConfigureAwait(false)).TapAsync(tap).ConfigureAwait(false);

        """,
        """
            /// <summary>Checks a rule, and goes to the red track with <paramref name="error"/> when it is not met, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="predicate">The rule the value must meet. It is awaited.</param>
            /// <param name="error">The error to switch to when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            public async Task<__SRC__> EnsureAsync(__FN_TBOOL__ predicate, Error error) =>
                await (await source.ConfigureAwait(false)).EnsureAsync(predicate, error).ConfigureAwait(false);

        """,
        """
            /// <summary>Checks a rule, and goes to the red track with an error built from the value when it is not met, with an async function. Works on an async chain: awaits it first.</summary>
            /// <param name="predicate">The rule the value must meet. It is awaited.</param>
            /// <param name="error">Builds the error from the value; called only when the rule is not met.</param>
            /// <returns>This result when the rule holds or it is already on the red track; otherwise the error.</returns>
            public async Task<__SRC__> EnsureAsync(__FN_TBOOL__ predicate, __FN_ERR__ error) =>
                await (await source.ConfigureAwait(false)).EnsureAsync(predicate, error).ConfigureAwait(false);

        """,
        """
            /// <summary>Leaves the railway: one function per track, and a plain value back, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="TOut">The type both functions return.</typeparam>
            /// <param name="onOk">Turns the value into the outcome, on the green track. It is awaited.</param>
            /// <param name="onError">Turns the error into the outcome, on the red track. It is awaited.</param>
            /// <returns>The outcome of the function for the track the result is on.</returns>
            public async Task<TOut> MatchAsync__MG_TOUT__(__FN_TTOUT__ onOk, Func<Error, Task<TOut>> onError) =>
                await (await source.ConfigureAwait(false)).MatchAsync(onOk, onError).ConfigureAwait(false);

        """,
        """
            /// <summary>Leaves the railway for side effects only: one action per track, nothing back, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <param name="onOk">Runs with the value on the green track. It is awaited.</param>
            /// <param name="onError">Runs with the error on the red track. It is awaited.</param>
            /// <returns>A task that completes when the action for the track has run.</returns>
            public async Task SwitchAsync(__FN_T__ onOk, Func<Error, Task> onError) =>
                await (await source.ConfigureAwait(false)).SwitchAsync(onOk, onError).ConfigureAwait(false);

        """,
    ];

    public const string TaskCombineAsync =
        """
            /// <summary>Adds a value based on the current one and keeps both; sequential, stops at the first error, with an async function. Works on an async chain: awaits it first, so the chain needs one <c>await</c> at the end.</summary>
            /// <typeparam name="U">The type of the new value.</typeparam>
            /// <param name="combine">The next step, given the current value. Its value is added to the tuple. It is awaited.</param>
            /// <returns>The current value or values and the new one as one tuple, or the first error.</returns>
            public async Task<Result<__CT__>> CombineAsync__MG_U__(__FN_TRU__ combine) =>
                await (await source.ConfigureAwait(false)).CombineAsync(combine).ConfigureAwait(false);

        """;
}
