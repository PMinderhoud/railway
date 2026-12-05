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
public readonly union Result<T>(Ok<T>, Error)
{
    /// <summary>
    /// Puts a plain value on the green track, so a method returning <see cref="Result{T}"/> can
    /// <c>return value;</c>. An <see cref="Error"/> still goes to the red track through the union's
    /// own conversion. Not applied for interface types: a C# rule. Use <c>ToResult()</c> there.
    /// </summary>
    public static implicit operator Result<T>(T value) => new Ok<T>(value);
}

/// <summary>
/// The outcome of an operation that returns no value, such as an update or a delete:
/// either <see cref="Ok"/> or an <see cref="Error"/>.
/// </summary>
public readonly union Result(Ok, Error)
{
    /// <summary>A successful result without a value.</summary>
    public static Result Success => new(Ok.Instance);
}

// A switch on a result ends in "null => throw ResultInternal.Empty()" as an expression, but in "default:" as a
// statement: Roslyn 5.12 (SDK 11.0.100) emits invalid IL for an exhaustive switch statement on a union with
// "case null:" at the end of a method, and the CLR throws InvalidProgramException. Fixed for SDK 11.0.101:
// https://github.com/dotnet/roslyn/issues/85809
internal static class ResultInternal
{
    internal static InvalidOperationException Empty() =>
        new("The Result is empty: a default Result holds neither a value nor an error. Create results through Ok, Error or the Railway methods.");
}
