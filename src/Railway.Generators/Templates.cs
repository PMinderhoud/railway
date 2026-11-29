namespace Railway.Generators;

/// <summary>
/// Method templates, filled per arity by <see cref="Arity.Fill"/>. Tokens: __SRC__ source type,
/// /__MG_U__/__MG_TOUT__ type parameter lists, __FN_*__ delegate types, __ACT__ action type,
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

    public const string MapError =
        """
            /// <summary>Changes the error, when on the red track.</summary>
            public __SRC__ MapError(Func<Error, Error> map)
            {
                ArgumentNullException.ThrowIfNull(map);
                return source.Value is Error error ? new __SRC__(map(error)) : source;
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
            /// <summary>Match on an async chain.</summary>
            public async Task<TOut> Match__MG_TOUT__(__FN_TOUT__ onOk, Func<Error, TOut> onError) =>
                (await source.ConfigureAwait(false)).Match(onOk, onError);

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

    public const string TaskWithoutValue =
        """
            /// <summary>WithoutValue on an async chain.</summary>
            public async Task<Result> WithoutValue() =>
                (await source.ConfigureAwait(false)).WithoutValue();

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
            /// <summary>MatchAsync on an async chain.</summary>
            public async Task<TOut> MatchAsync__MG_TOUT__(__FN_TTOUT__ onOk, Func<Error, Task<TOut>> onError) =>
                await (await source.ConfigureAwait(false)).MatchAsync(onOk, onError).ConfigureAwait(false);

        """,
    ];

    public const string TaskCombineAsync =
        """
            /// <summary>CombineAsync on an async chain.</summary>
            public async Task<Result<__CT__>> CombineAsync__MG_U__(__FN_TRU__ combine) =>
                await (await source.ConfigureAwait(false)).CombineAsync(combine).ConfigureAwait(false);

        """;
}
