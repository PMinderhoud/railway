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
            public __SRC__ Ensure(__FN_BOOL__ predicate, __FN_ERR__ error)
            {
                ArgumentNullException.ThrowIfNull(predicate);
                ArgumentNullException.ThrowIfNull(error);
                return source.Value is __OKIS__ && !predicate(__ARGS__) ? new __SRC__(error(__ARGS__)) : source;
            }

        """,
        """
            /// <summary>Leaves the railway: one function per track, and a plain value back.</summary>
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

        """;

    public const string MapError =
        """
            /// <summary>Changes the error, when on the red track.</summary>
            public __SRC__ MapError(Func<Error, Error> map)
            {
                ArgumentNullException.ThrowIfNull(map);
                return source.Value is Error error ? new __SRC__(map(error)) : source;
            }

        """;

    public const string TapError =
        """
            /// <summary>Does something with the error without changing it, such as logging, when on the red track.</summary>
            public __SRC__ TapError(Action<Error> tap)
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is Error error)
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
            public __SRC__ Recover<TError>(Func<TError, __SRC__> recover) where TError : Error
            {
                ArgumentNullException.ThrowIfNull(recover);
                return source.Value is TError error ? recover(error) : source;
            }

        """;

    public const string RecoverAsync =
        """
            /// <summary>Gets back to the green track with an async function, when on the red track.</summary>
            public async Task<__SRC__> RecoverAsync(Func<Error, Task<__SRC__>> recover)
            {
                ArgumentNullException.ThrowIfNull(recover);
                return source.Value is Error error ? await recover(error).ConfigureAwait(false) : source;
            }

            /// <summary>Gets back to the green track with an async function, only from a <typeparamref name="TError"/>: <c>RecoverAsync((NotFoundError e) => …)</c>.</summary>
            public async Task<__SRC__> RecoverAsync<TError>(Func<TError, Task<__SRC__>> recover) where TError : Error
            {
                ArgumentNullException.ThrowIfNull(recover);
                return source.Value is TError error ? await recover(error).ConfigureAwait(false) : source;
            }

        """;

    public const string TapErrorAsync =
        """
            /// <summary>Does something async with the error without changing it, when on the red track.</summary>
            public async Task<__SRC__> TapErrorAsync(Func<Error, Task> tap)
            {
                ArgumentNullException.ThrowIfNull(tap);
                if (source.Value is Error error)
                    await tap(error).ConfigureAwait(false);
                return source;
            }

        """;

    public const string WithoutValue =
        """
            /// <summary>Drops the value and keeps only success or failure.</summary>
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
            /// <summary>Does something async with the value without changing it, when on the green track.</summary>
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
            /// <summary>Map on an async chain.</summary>
            public async Task<Result<U>> Map__MG_U__(__FN_U__ map) =>
                (await source.ConfigureAwait(false)).Map(map);

        """,
        """
            /// <summary>Bind on an async chain.</summary>
            public async Task<Result<U>> Bind__MG_U__(__FN_RU__ bind) =>
                (await source.ConfigureAwait(false)).Bind(bind);

        """,
        """
            /// <summary>Bind to a result without a value, on an async chain.</summary>
            public async Task<Result> Bind(__FN_R__ bind) =>
                (await source.ConfigureAwait(false)).Bind(bind);

        """,
        """
            /// <summary>Tap on an async chain.</summary>
            public async Task<__SRC__> Tap(__ACT__ tap) =>
                (await source.ConfigureAwait(false)).Tap(tap);

        """,
        """
            /// <summary>Ensure on an async chain.</summary>
            public async Task<__SRC__> Ensure(__FN_BOOL__ predicate, Error error) =>
                (await source.ConfigureAwait(false)).Ensure(predicate, error);

        """,
        """
            /// <summary>Ensure with an error built from the value, on an async chain.</summary>
            public async Task<__SRC__> Ensure(__FN_BOOL__ predicate, __FN_ERR__ error) =>
                (await source.ConfigureAwait(false)).Ensure(predicate, error);

        """,
        """
            /// <summary>Match on an async chain.</summary>
            public async Task<TOut> Match__MG_TOUT__(__FN_TOUT__ onOk, Func<Error, TOut> onError) =>
                (await source.ConfigureAwait(false)).Match(onOk, onError);

        """,
        """
            /// <summary>Switch on an async chain.</summary>
            public async Task Switch(__ACT__ onOk, Action<Error> onError) =>
                (await source.ConfigureAwait(false)).Switch(onOk, onError);

        """,
    ];

    public const string TaskCombine =
        """
            /// <summary>Combine on an async chain.</summary>
            public async Task<Result<__CT__>> Combine__MG_U__(__FN_RU__ combine) =>
                (await source.ConfigureAwait(false)).Combine(combine);

        """;

    public const string TaskMapError =
        """
            /// <summary>MapError on an async chain.</summary>
            public async Task<__SRC__> MapError(Func<Error, Error> map) =>
                (await source.ConfigureAwait(false)).MapError(map);

        """;

    public const string TaskTapError =
        """
            /// <summary>TapError on an async chain.</summary>
            public async Task<__SRC__> TapError(Action<Error> tap) =>
                (await source.ConfigureAwait(false)).TapError(tap);

        """;

    public const string TaskRecover =
        """
            /// <summary>Recover on an async chain.</summary>
            public async Task<__SRC__> Recover(Func<Error, __SRC__> recover) =>
                (await source.ConfigureAwait(false)).Recover(recover);

            /// <summary>Recover from one error type on an async chain.</summary>
            public async Task<__SRC__> Recover<TError>(Func<TError, __SRC__> recover) where TError : Error =>
                (await source.ConfigureAwait(false)).Recover(recover);

        """;

    public const string TaskRecoverAsync =
        """
            /// <summary>RecoverAsync on an async chain.</summary>
            public async Task<__SRC__> RecoverAsync(Func<Error, Task<__SRC__>> recover) =>
                await (await source.ConfigureAwait(false)).RecoverAsync(recover).ConfigureAwait(false);

            /// <summary>RecoverAsync from one error type on an async chain.</summary>
            public async Task<__SRC__> RecoverAsync<TError>(Func<TError, Task<__SRC__>> recover) where TError : Error =>
                await (await source.ConfigureAwait(false)).RecoverAsync(recover).ConfigureAwait(false);

        """;

    public const string TaskTapErrorAsync =
        """
            /// <summary>TapErrorAsync on an async chain.</summary>
            public async Task<__SRC__> TapErrorAsync(Func<Error, Task> tap) =>
                await (await source.ConfigureAwait(false)).TapErrorAsync(tap).ConfigureAwait(false);

        """;

    public const string TaskWithoutValue =
        """
            /// <summary>WithoutValue on an async chain.</summary>
            public async Task<Result> WithoutValue() =>
                (await source.ConfigureAwait(false)).WithoutValue();

        """;

    public const string TaskValueOrThrow =
        """
            /// <summary>ValueOrThrow on an async chain.</summary>
            public async Task<T1> ValueOrThrow(string? reason = null) =>
                (await source.ConfigureAwait(false)).ValueOrThrow(reason);

        """;

    public const string TaskThrowIfError =
        """
            /// <summary>ThrowIfError on an async chain.</summary>
            public async Task ThrowIfError(string? reason = null) =>
                (await source.ConfigureAwait(false)).ThrowIfError(reason);

        """;

    public const string TaskValueOr =
        """
            /// <summary>ValueOr on an async chain.</summary>
            public async Task<T1> ValueOr(T1 fallback) =>
                (await source.ConfigureAwait(false)).ValueOr(fallback);

            /// <summary>ValueOr with a fallback built from the error, on an async chain.</summary>
            public async Task<T1> ValueOr(Func<Error, T1> fallback) =>
                (await source.ConfigureAwait(false)).ValueOr(fallback);

        """;

    // ---- Task source, async function ----

    public static readonly string[] TaskAsync =
    [
        """
            /// <summary>MapAsync on an async chain.</summary>
            public async Task<Result<U>> MapAsync__MG_U__(__FN_TU__ map) =>
                await (await source.ConfigureAwait(false)).MapAsync(map).ConfigureAwait(false);

        """,
        """
            /// <summary>BindAsync on an async chain.</summary>
            public async Task<Result<U>> BindAsync__MG_U__(__FN_TRU__ bind) =>
                await (await source.ConfigureAwait(false)).BindAsync(bind).ConfigureAwait(false);

        """,
        """
            /// <summary>BindAsync to a result without a value, on an async chain.</summary>
            public async Task<Result> BindAsync(__FN_TR__ bind) =>
                await (await source.ConfigureAwait(false)).BindAsync(bind).ConfigureAwait(false);

        """,
        """
            /// <summary>TapAsync on an async chain.</summary>
            public async Task<__SRC__> TapAsync(__FN_T__ tap) =>
                await (await source.ConfigureAwait(false)).TapAsync(tap).ConfigureAwait(false);

        """,
        """
            /// <summary>EnsureAsync on an async chain.</summary>
            public async Task<__SRC__> EnsureAsync(__FN_TBOOL__ predicate, Error error) =>
                await (await source.ConfigureAwait(false)).EnsureAsync(predicate, error).ConfigureAwait(false);

        """,
        """
            /// <summary>EnsureAsync with an error built from the value, on an async chain.</summary>
            public async Task<__SRC__> EnsureAsync(__FN_TBOOL__ predicate, __FN_ERR__ error) =>
                await (await source.ConfigureAwait(false)).EnsureAsync(predicate, error).ConfigureAwait(false);

        """,
        """
            /// <summary>MatchAsync on an async chain.</summary>
            public async Task<TOut> MatchAsync__MG_TOUT__(__FN_TTOUT__ onOk, Func<Error, Task<TOut>> onError) =>
                await (await source.ConfigureAwait(false)).MatchAsync(onOk, onError).ConfigureAwait(false);

        """,
        """
            /// <summary>SwitchAsync on an async chain.</summary>
            public async Task SwitchAsync(__FN_T__ onOk, Func<Error, Task> onError) =>
                await (await source.ConfigureAwait(false)).SwitchAsync(onOk, onError).ConfigureAwait(false);

        """,
    ];

    public const string TaskCombineAsync =
        """
            /// <summary>CombineAsync on an async chain.</summary>
            public async Task<Result<__CT__>> CombineAsync__MG_U__(__FN_TRU__ combine) =>
                await (await source.ConfigureAwait(false)).CombineAsync(combine).ConfigureAwait(false);

        """;
}
