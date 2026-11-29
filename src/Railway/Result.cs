namespace Railway;

/// <summary>The success case of a <see cref="Result{T}"/>: holds the value.</summary>
public sealed record class Ok<T>(T Value);

/// <summary>The success case of a <see cref="Result"/>: carries no value.</summary>
public sealed record class Ok
{
    /// <summary>The single shared instance, so a success allocates nothing.</summary>
    public static Ok Instance { get; } = new();

    private Ok() { }
}

/// <summary>
/// The outcome of an operation that returns a value: either <see cref="Ok{T}"/> (the green track)
/// or an <see cref="Error"/> (the red track).
/// </summary>
public union Result<T>(Ok<T>, Error);

/// <summary>
/// The outcome of an operation that returns no value, such as an update or a delete:
/// either <see cref="Ok"/> or an <see cref="Error"/>.
/// </summary>
public union Result(Ok, Error)
{
    /// <summary>A successful result without a value.</summary>
    public static Result Success => new(Ok.Instance);
}

internal static class ResultInternal
{
    internal static InvalidOperationException Empty() =>
        new("The Result is empty: a default Result holds neither a value nor an error. Create results through Ok, Error or the Railway methods.");
}
