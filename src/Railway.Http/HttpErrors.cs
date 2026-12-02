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
                ? new Result<T>(new UnexpectedError(message: "The response body is empty or null"))
                : new Result<T>(new Ok<T>(value));
        }
        catch (JsonException ex)
        {
            return new Result<T>(new UnexpectedError(ex, "The response body is not valid JSON for the expected type"));
        }
        catch (Exception ex) when (IsDroppedConnection(ex))
        {
            return new Result<T>(new UnavailableError());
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
            404 => NotFound(response, message),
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

    private static NotFoundError NotFound(HttpResponseMessage response, string? message)
    {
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
        IReadOnlyDictionary<string, string[]>? Fields, IReadOnlyList<Error>? Errors)
    {
        private static readonly Problem None = new(null, null, null, null, null, null);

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

        /// <summary>An aggregate problem's <c>errors</c>: a list of code and message.</summary>
        private static List<Error> ReadErrors(JsonElement errors) =>
            errors.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.Object)
                .Select(e => new Error(String(e, "code") ?? "unknown", String(e, "message") ?? ""))
                .ToList();
    }
}
