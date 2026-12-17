using System.Globalization;
using System.Text.Json;

namespace Railway.Http;

/// <summary>Maps responses and failed requests to Railway errors: the inverse of <c>ToHttpProblem()</c>.</summary>
internal static class HttpErrors
{
    /// <summary>Awaits the request; a failed connection or an HttpClient timeout becomes an error, the caller's cancellation propagates.</summary>
    internal static async Task<(HttpResponseMessage? Response, Error? Error)> SendAsync(Task<HttpResponseMessage> request)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return (await request.ConfigureAwait(false), null);
        }
        catch (HttpRequestException)
        {
            return (null, new UnavailableError());
        }
        catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
        {
            return (null, new TimeoutError());
        }
    }

    internal static async Task<Result<T>> ReadValueAsync<T>(Func<CancellationToken, Task<T?>> read, CancellationToken cancellationToken)
    {
        try
        {
            var value = await read(cancellationToken).ConfigureAwait(false);
            return value is null
                ? new UnexpectedError(message: "The response body is empty or null")
                : new Ok<T>(value);
        }
        catch (JsonException ex)
        {
            return new UnexpectedError(ex, "The response body is not valid JSON for the expected type");
        }
        catch (Exception ex) when (IsDroppedConnection(ex))
        {
            return new UnavailableError();
        }
    }

    /// <summary>The connection was lost while reading the body, which happens after <c>ResponseHeadersRead</c>.</summary>
    private static bool IsDroppedConnection(Exception exception) => exception is HttpRequestException or IOException;

    /// <summary>The error for a status that is not a success, with the message and fields from a ProblemDetails body.</summary>
    internal static async Task<Error> FromResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var problem = await Problem.ReadAsync(response, cancellationToken).ConfigureAwait(false);
        string? message = problem.Title ?? problem.Detail;
        int status = (int)response.StatusCode;
        TimeSpan? retryAfter = RetryAfter(response);

        return status switch
        {
            400 when problem.Errors is { } errors => new AggregateError(errors),
            400 => new ValidationError(problem.Fields ?? new Dictionary<string, string[]>(), message),
            401 => new UnauthorizedError(message),
            403 => new ForbiddenError(message),
            404 => NotFound(response, problem, message),
            408 or 504 => new TimeoutError(message),
            409 => new ConflictError(message),
            422 => new BusinessRuleError(problem.Rule ?? "unprocessable", message),
            429 => new RateLimitedError(retryAfter, message),
            502 or 503 => new UnavailableError(retryAfter, message),
            >= 500 => new UnexpectedError(message: message),
            _ => new Error(
                problem.Code ?? string.Create(CultureInfo.InvariantCulture, $"http_{status}"),
                message ?? string.Create(CultureInfo.InvariantCulture, $"The request failed with status {status}")),
        };
    }

    private static NotFoundError NotFound(HttpResponseMessage response, Problem problem, string? message)
    {
        if (problem.Resource is { } resource)
            return new NotFoundError(resource, Problem.ParseId(problem.Id, problem.IdType), message);

        string path = response.RequestMessage?.RequestUri is { } uri
            ? (uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString)
            : "The resource";
        return new NotFoundError(path, string.Empty, message ?? $"{path} was not found");
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        if (header?.Delta is { } delta)
            return delta;
        if (header?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return null;
    }

    /// <summary>The fields of a ProblemDetails body that map onto Railway errors; all null without a readable body.</summary>
    private sealed record Problem(
        string? Title, string? Detail, string? Code, string? Rule,
        string? Resource, string? Id, string? IdType,
        IReadOnlyDictionary<string, string[]>? Fields, IReadOnlyList<Error>? Errors)
    {
        private static readonly Problem None = new(null, null, null, null, null, null, null, null, null);

        internal static async Task<Problem> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            string? mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType is null || !mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
                return None;

            try
            {
                var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                        return None;

                    JsonElement errors = root.TryGetProperty("errors", out var e) ? e : default;
                    return new Problem(
                        String(root, "title"), String(root, "detail"), String(root, "code"), String(root, "rule"),
                        String(root, "resource"), String(root, "id"), String(root, "idType"),
                        errors.ValueKind == JsonValueKind.Object ? ReadFields(errors) : null,
                        errors.ValueKind == JsonValueKind.Array ? ReadErrors(errors) : null);
                }
            }
            catch (JsonException)
            {
                return None;
            }
            catch (Exception ex) when (IsDroppedConnection(ex))
            {
                return None;        // the status is known, so the error is too
            }
        }

        private static string? String(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        /// <summary>A validation problem's <c>errors</c>: field name to messages.</summary>
        private static Dictionary<string, string[]> ReadFields(JsonElement errors)
        {
            var fields = new Dictionary<string, string[]>();
            foreach (var field in errors.EnumerateObject())
            {
                fields[field.Name] = field.Value.ValueKind == JsonValueKind.Array
                    ? field.Value.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String).Select(m => m.GetString()!).ToArray()
                    : field.Value.ValueKind == JsonValueKind.String ? [field.Value.GetString()!] : [];
            }

            return fields;
        }

        /// <summary>An aggregate problem's <c>errors</c>: a list of errors, each read back into its own type.</summary>
        private static List<Error> ReadErrors(JsonElement errors) =>
            errors.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.Object)
                .Select(ReadError)
                .ToList();

        /// <summary>
        /// One error of an aggregate problem, by its code: the standard errors get their own type and details back,
        /// any other code becomes a plain <see cref="Error"/>.
        /// </summary>
        private static Error ReadError(JsonElement error)
        {
            string code = String(error, "code") ?? "unknown";
            string? message = String(error, "message");
            return code switch
            {
                "validation" => new ValidationError(
                    error.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Object
                        ? ReadFields(fields)
                        : new Dictionary<string, string[]>(),
                    message),
                "business_rule" => new BusinessRuleError(String(error, "rule") ?? "unprocessable", message),
                "not_found" => new NotFoundError(
                    String(error, "resource") ?? "The resource",
                    ParseId(String(error, "id"), String(error, "idType")),
                    message),
                "conflict" => new ConflictError(message),
                "unauthorized" => new UnauthorizedError(message),
                "forbidden" => new ForbiddenError(message),
                "timeout" => new TimeoutError(message),
                "unavailable" => new UnavailableError(Seconds(error, "retryAfter"), message),
                "rate_limited" => new RateLimitedError(Seconds(error, "retryAfter"), message),
                "multiple" when error.TryGetProperty("errors", out var inner) && inner.ValueKind == JsonValueKind.Array =>
                    new AggregateError(ReadErrors(inner)),
                _ => new Error(code, message ?? string.Empty),
            };
        }

        /// <summary>
        /// The id in the type <paramref name="idType"/> names: <c>int</c>, <c>long</c> or <c>guid</c>. Text that does
        /// not fit that type, an unknown type and a missing type all keep the id as a string.
        /// </summary>
        internal static object ParseId(string? id, string? idType)
        {
            if (id is null)
                return string.Empty;

            return idType switch
            {
                "int" when int.TryParse(id, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) => value,
                "long" when long.TryParse(id, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) => value,
                "guid" when Guid.TryParse(id, out var value) => value,
                _ => id,
            };
        }

        private static TimeSpan? Seconds(JsonElement error, string name) =>
            error.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var seconds) && seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds
                ? TimeSpan.FromSeconds(seconds)
                : null;
    }
}
