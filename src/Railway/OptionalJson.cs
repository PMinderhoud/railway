using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Railway;

/// <summary>
/// Reads and writes an <see cref="Optional{T}"/> as its value: a JSON <c>null</c> becomes <c>Set(null)</c>, and a
/// property that is missing stays <see cref="Unset"/>, because it is never read. Writing an <see cref="Unset"/> throws:
/// leave such a property out with <c>WithOptionalSupport()</c>, so "not provided" stays distinct from <c>null</c>.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed class OptionalJsonConverter<T> : JsonConverter<Optional<T>>
{
    /// <summary>True: a JSON <c>null</c> must reach <see cref="Read"/>, where it becomes <c>Set(null)</c>.</summary>
    public override bool HandleNull => true;

    /// <summary>Reads the value with the options' contract for <typeparamref name="T"/>, so it works with native AOT.</summary>
    /// <param name="reader">The reader, at the property's value.</param>
    /// <param name="typeToConvert">Always <see cref="Optional{T}"/>.</param>
    /// <param name="options">The options; they must know <typeparamref name="T"/>.</param>
    /// <returns>The provided value, which may be <c>null</c>.</returns>
    public override Optional<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (reader.TokenType == JsonTokenType.Null)
        {
            if (default(T) is not null)
                throw new JsonException($"null is not a valid {typeof(T).Name}; use Optional<{typeof(T).Name}?> to allow clearing the value.");
            return new Optional<T>(new Set<T>(default!));
        }

        var value = JsonSerializer.Deserialize(ref reader, ValueTypeInfo(options));
        return new Optional<T>(new Set<T>(value!));
    }

    /// <summary>Writes the provided value, or throws for <see cref="Unset"/>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The optional to write.</param>
    /// <param name="options">The options; they must know <typeparamref name="T"/>.</param>
    /// <exception cref="InvalidOperationException">The optional is <see cref="Unset"/>.</exception>
    public override void Write(Utf8JsonWriter writer, Optional<T> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(options);
        if (value.Value is not Set<T> set)
        {
            throw new InvalidOperationException(
                "An Unset Optional cannot be written: it would become null, which means something else. " +
                "Call WithOptionalSupport() on the JSON options to leave Unset properties out.");
        }

        JsonSerializer.Serialize(writer, set.Value, ValueTypeInfo(options));
    }

    /// <summary>
    /// The options' contract for <typeparamref name="T"/>. A source-generated context does not look inside a type with its
    /// own converter, so it only knows <typeparamref name="T"/> when it is listed itself.
    /// </summary>
    private static JsonTypeInfo<T> ValueTypeInfo(JsonSerializerOptions options)
    {
        try
        {
            return (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));
        }
        catch (NotSupportedException ex)
        {
            throw new NotSupportedException(
                $"The JSON options know Optional<{typeof(T).Name}> but not {typeof(T).Name} itself. A source-generated " +
                $"JsonSerializerContext does not look inside an Optional: add [JsonSerializable(typeof({typeof(T).Name}))] to it.", ex);
        }
    }
}

/// <summary>
/// Gives System.Text.Json the converter for each <see cref="Optional{T}"/>. It finds them in
/// <see cref="OptionalJsonConverters"/> instead of creating them with reflection, so it works with native AOT.
/// </summary>
public sealed class OptionalJsonConverterFactory : JsonConverterFactory
{
    /// <summary>True for every <see cref="Optional{T}"/>.</summary>
    /// <param name="typeToConvert">The type to check.</param>
    public override bool CanConvert(Type typeToConvert)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);
        return typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Optional<>);
    }

    /// <summary>The registered converter for <paramref name="typeToConvert"/>.</summary>
    /// <param name="typeToConvert">An <see cref="Optional{T}"/>.</param>
    /// <param name="options">Not used.</param>
    /// <exception cref="InvalidOperationException">The type was never registered.</exception>
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        OptionalJsonConverters.Get(typeToConvert);
}

/// <summary>
/// The converters for each <see cref="Optional{T}"/>, registered without reflection. The Railway source generator
/// registers every <c>Optional&lt;X&gt;</c> it finds in your code when your assembly loads; call
/// <see cref="Register{T}"/> yourself only for one it cannot see, such as an <c>Optional&lt;T&gt;</c> in generic code.
/// </summary>
public static class OptionalJsonConverters
{
    private static readonly ConcurrentDictionary<Type, JsonConverter> Converters = new();

    /// <summary>Registers the converter for <see cref="Optional{T}"/>. Registering the same type again does nothing.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    public static void Register<T>() => Converters.TryAdd(typeof(Optional<T>), new OptionalJsonConverter<T>());

    internal static JsonConverter Get(Type optionalType) =>
        Converters.TryGetValue(optionalType, out var converter)
            ? converter
            : throw new InvalidOperationException(
                $"No JSON converter is registered for {Describe(optionalType)}. The Railway source generator registers " +
                "every Optional<X> it finds in your code; for one it cannot see, such as an Optional<T> in generic code or of a private type, " +
                $"call OptionalJsonConverters.Register<{optionalType.GetGenericArguments()[0].Name}>() at startup.");

    private static string Describe(Type optionalType) => $"Optional<{optionalType.GetGenericArguments()[0].Name}>";
}

/// <summary>JSON options and resolvers that handle <see cref="Optional{T}"/> the PATCH way.</summary>
public static class OptionalJsonExtensions
{
    extension(JsonSerializerOptions options)
    {
        /// <summary>
        /// Leaves <see cref="Unset"/> properties out when writing, so "not provided" is not sent as <c>null</c>. Reading
        /// needs nothing: the converter comes with the type. The options must have a <c>TypeInfoResolver</c>, such as your
        /// <c>JsonSerializerContext</c>, and must not be in use yet.
        /// </summary>
        /// <returns>The same options, for chaining.</returns>
        /// <example>
        /// <code>
        /// var options = new JsonSerializerOptions { TypeInfoResolver = AppJson.Default }.WithOptionalSupport();
        /// </code>
        /// </example>
        public JsonSerializerOptions WithOptionalSupport()
        {
            ArgumentNullException.ThrowIfNull(options);
            var resolver = options.TypeInfoResolver ?? throw new InvalidOperationException(
                "The JSON options have no TypeInfoResolver yet: set one, such as your JsonSerializerContext, before WithOptionalSupport().");
            options.TypeInfoResolver = resolver.WithOptionalSupport();
            return options;
        }
    }

    extension(IJsonTypeInfoResolver resolver)
    {
        /// <summary>This resolver, with <see cref="Unset"/> properties left out when writing.</summary>
        /// <returns>A resolver that wraps this one.</returns>
        public IJsonTypeInfoResolver WithOptionalSupport()
        {
            ArgumentNullException.ThrowIfNull(resolver);
            return resolver.WithAddedModifier(SkipUnset);
        }
    }

    /// <summary>
    /// The modifier behind <c>WithOptionalSupport()</c>: an <see cref="Optional{T}"/> property that is <see cref="Unset"/>
    /// is not written. Add it yourself with <c>WithAddedModifier</c> where you build a resolver by hand.
    /// </summary>
    /// <param name="typeInfo">The contract to change; only objects are changed.</param>
    public static void SkipUnset(JsonTypeInfo typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        if (typeInfo.Kind != JsonTypeInfoKind.Object)
            return;

        foreach (var property in typeInfo.Properties)
        {
            if (!IsOptional(property.PropertyType))
                continue;
            var earlier = property.ShouldSerialize;
            property.ShouldSerialize = (owner, value) =>
                value is not IUnion { Value: Unset } && (earlier is null || earlier(owner, value));
        }
    }

    private static bool IsOptional(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Optional<>);
}
