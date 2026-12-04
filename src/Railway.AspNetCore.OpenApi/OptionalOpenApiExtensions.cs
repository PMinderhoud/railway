using System.Reflection;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Railway.AspNetCore.OpenApi;

/// <summary>Describes <see cref="Optional{T}"/> properties in the OpenAPI document the way they are used in a PATCH.</summary>
public static class OptionalOpenApiExtensions
{
    extension(OpenApiOptions options)
    {
        /// <summary>
        /// Describes each <see cref="Optional{T}"/> property as its value: an <c>Optional&lt;string?&gt;</c> becomes a
        /// string that may be <c>null</c>, and it is no longer listed as required, because leaving it out is the point.
        /// Without this, an Optional shows up as a required property of unknown type.
        /// </summary>
        /// <returns>The same options, for chaining.</returns>
        /// <example>
        /// <code>
        /// builder.Services.AddOpenApi(options => options.AddOptionalSupport());
        /// </code>
        /// </example>
        public OpenApiOptions AddOptionalSupport()
        {
            ArgumentNullException.ThrowIfNull(options);

            // Inline: Optional<int> and Optional<int?> would otherwise share one component, with one nullability.
            var createReferenceId = options.CreateSchemaReferenceId;
            options.CreateSchemaReferenceId = typeInfo => OptionalSchemaTransformer.IsOptional(typeInfo.Type) ? null : createReferenceId(typeInfo);
            options.AddSchemaTransformer(new OptionalSchemaTransformer());
            return options;
        }
    }
}

/// <summary>Replaces each Optional property of an object with the schema of its value, and drops it from <c>required</c>.</summary>
internal sealed class OptionalSchemaTransformer : IOpenApiSchemaTransformer
{
    public async Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Kind != JsonTypeInfoKind.Object || schema.Properties is null)
            return;

        foreach (var property in context.JsonTypeInfo.Properties)
        {
            if (!IsOptional(property.PropertyType) || !schema.Properties.ContainsKey(property.Name))
                continue;

            var valueType = property.PropertyType.GetGenericArguments()[0];
            var valueSchema = await context.GetOrCreateSchemaAsync(valueType, null, cancellationToken).ConfigureAwait(false);
            // ASP.NET Core adds null at the property, not in the type's schema, so do the same: an Optional<X> property
            // is described exactly like a plain X property.
            if (Nullable.GetUnderlyingType(valueType) is not null || (!valueType.IsValueType && AllowsNull(property)))
                valueSchema.Type |= JsonSchemaType.Null;

            schema.Properties[property.Name] = valueSchema;
            schema.Required?.Remove(property.Name);
        }
    }

    internal static bool IsOptional(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Optional<>);

    /// <summary>
    /// Whether the property is declared as <c>Optional&lt;X?&gt;</c>: string and string? are one runtime type, so only the
    /// nullable annotation tells. Without the metadata, such as when it is trimmed away, null is allowed.
    /// </summary>
    private static bool AllowsNull(JsonPropertyInfo property)
    {
        try
        {
            var nullability = property.AttributeProvider switch
            {
                PropertyInfo info => new NullabilityInfoContext().Create(info),
                FieldInfo info => new NullabilityInfoContext().Create(info),
                ParameterInfo info => new NullabilityInfoContext().Create(info),
                _ => null,
            };
            return nullability is not { GenericTypeArguments: [{ ReadState: NullabilityState.NotNull }] };
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }
}
