using System.Runtime.CompilerServices;

namespace Railway;

/// <summary>The provided case of an <see cref="Optional{T}"/>: holds the value, which may be <c>null</c>.</summary>
/// <param name="Value">The provided value; <c>null</c> when null was provided, such as to clear a field.</param>
public sealed record class Set<T>(T Value);

/// <summary>The not-provided case of an <see cref="Optional{T}"/>: keep the current value.</summary>
public sealed record class Unset
{
    /// <summary>The single shared instance, so an unset optional allocates nothing.</summary>
    public static Unset Instance { get; } = new();

    private Unset() { }
}

/// <summary>
/// Whether a value was provided, mainly for PATCH requests: <see cref="Unset"/> means keep the current value,
/// <c>Set(null)</c> means clear it, and <c>Set(value)</c> means use it. Where <see cref="Result{T}"/> says whether a step
/// succeeded, <see cref="Optional{T}"/> says whether a value was given; <c>null</c> is a valid given value.
/// </summary>
/// <remarks>
/// A union struct rather than the <c>union</c> keyword, so that <c>default(Optional&lt;T&gt;)</c> is <see cref="Unset"/>:
/// a field that was never assigned was not provided. A <c>switch</c> needs only a <see cref="Set{T}"/> and an
/// <see cref="Unset"/> case. There is no instance <c>TryGetValue</c> for each case: both cases are classes, so
/// <see cref="Value"/> returns them without boxing, and the extension <c>TryGetValue(out var value)</c> can resolve.
/// </remarks>
/// <example>
/// <code>
/// string? text = update.Nickname switch
/// {
///     Set&lt;string?&gt;(var nickname) => nickname ?? "(cleared)",
///     Unset => "(unchanged)",
/// };
/// </code>
/// </example>
[Union]
[System.Text.Json.Serialization.JsonConverter(typeof(OptionalJsonConverterFactory))]
public readonly struct Optional<T> : IUnion
{
    private readonly Set<T>? _set;   // null means Unset, which includes default(Optional<T>)

    /// <summary>A provided value.</summary>
    /// <param name="value">The provided value, wrapped; its own value may be <c>null</c>.</param>
    public Optional(Set<T> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _set = value;
    }

    /// <summary>No provided value: the same as <c>default</c>.</summary>
    /// <param name="value">The <see cref="Unset"/> case.</param>
    public Optional(Unset value) => _set = null;

    /// <summary>The case: a <see cref="Set{T}"/> or <see cref="Unset.Instance"/>. Never <c>null</c>.</summary>
    public object Value => _set ?? (object)Unset.Instance;

    /// <summary>Always true: an optional is never empty, because <c>default</c> already means <see cref="Unset"/>.</summary>
    public bool HasValue => true;

    /// <summary>A provided value, so <c>Optional&lt;string?&gt; nickname = null;</c> means "provided as null".</summary>
    /// <param name="value">The provided value; may be <c>null</c>.</param>
    public static implicit operator Optional<T>(T value) => new(new Set<T>(value));
}
