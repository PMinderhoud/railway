using System.Globalization;
using System.Text.Json;

namespace Railway.AspNetCore;

/// <summary>
/// Writes an error as a JSON object with its code, its message and the details of its type, the same
/// details a response for that error alone carries. <c>Railway.Http</c> reads them back into the same type.
/// </summary>
internal static class ErrorDetails
{
    /// <summary>Writes <paramref name="errors"/> as a JSON array of error objects.</summary>
    internal static void WriteList(Utf8JsonWriter writer, IReadOnlyList<Error> errors)
    {
        writer.WriteStartArray();
        foreach (var error in errors)
            Write(writer, error);
        writer.WriteEndArray();
    }

    private static void Write(Utf8JsonWriter writer, Error error)
    {
        writer.WriteStartObject();
        writer.WriteString("code", error.Code);
        writer.WriteString("message", error.Message);
        switch (error)
        {
            case ValidationError validation:
                writer.WriteStartObject("fields");
                foreach (var (field, messages) in validation.Fields)
                {
                    writer.WriteStartArray(field);
                    foreach (var message in messages)
                        writer.WriteStringValue(message);
                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
                break;

            case BusinessRuleError rule:
                writer.WriteString("rule", rule.Rule);
                break;

            case NotFoundError notFound:
                var (id, idType) = FormatId(notFound.Id);
                writer.WriteString("resource", notFound.Resource);
                writer.WriteString("id", id);
                writer.WriteString("idType", idType);
                break;

            case UnavailableError { RetryAfter: { } wait }:
                writer.WriteNumber("retryAfter", Seconds(wait));
                break;

            case RateLimitedError { RetryAfter: { } wait }:
                writer.WriteNumber("retryAfter", Seconds(wait));
                break;

            case AggregateError aggregate:
                writer.WritePropertyName("errors");
                WriteList(writer, aggregate.Errors);
                break;
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// The id as text, and its type: <c>int</c>, <c>long</c>, <c>guid</c> or <c>string</c>. Any other type goes as
    /// its text with type <c>string</c>; for a strongly-typed id, pass its underlying value to the error instead.
    /// </summary>
    internal static (string Id, string IdType) FormatId(object? id) => id switch
    {
        null => (string.Empty, "string"),
        int value => (value.ToString(CultureInfo.InvariantCulture), "int"),
        long value => (value.ToString(CultureInfo.InvariantCulture), "long"),
        Guid value => (value.ToString("D", CultureInfo.InvariantCulture), "guid"),
        string value => (value, "string"),
        IFormattable value => (value.ToString(null, CultureInfo.InvariantCulture), "string"),
        _ => (id.ToString() ?? string.Empty, "string"),
    };

    /// <summary>Whole seconds, rounded up, as the Retry-After header has them.</summary>
    internal static long Seconds(TimeSpan wait) => (long)Math.Ceiling(wait.TotalSeconds);
}
