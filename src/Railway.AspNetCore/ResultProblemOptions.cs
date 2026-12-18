using System.Buffers;
using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Railway.AspNetCore;

/// <summary>
/// Maps error types to HTTP status codes for <see cref="ErrorHttpExtensions.ToHttpProblem"/>.
/// The most specific registration wins: the lookup walks from the error's own type up through its
/// base types, so a subclass of a standard error gets that error's status unless it is registered itself.
/// </summary>
public sealed class ResultProblemOptions
{
    private readonly Dictionary<Type, ErrorMapping> _mappings = new();
    private readonly ConcurrentDictionary<Type, ErrorMapping> _resolved = new();

    /// <summary>
    /// The standard mappings, used when the app registered no options. Internal, so no code can change the
    /// mappings of every app in the process: an app changes its own through <c>AddResultProblems</c>.
    /// </summary>
    internal static ResultProblemOptions Default { get; } = new();

    /// <summary>Starts with the standard mappings, such as 404 for a <see cref="NotFoundError"/>; <c>Map</c> adds or replaces one.</summary>
    public ResultProblemOptions()
    {
        Map<ValidationError>(StatusCodes.Status400BadRequest);
        Map<UnauthorizedError>(StatusCodes.Status401Unauthorized);
        Map<ForbiddenError>(StatusCodes.Status403Forbidden);
        Map<NotFoundError>(StatusCodes.Status404NotFound,
            static (error, problem) =>
            {
                var (id, idType) = ErrorDetails.FormatId(error.Id);
                problem.Extensions["resource"] = error.Resource;
                problem.Extensions["id"] = id;
                problem.Extensions["idType"] = idType;
            });
        Map<ConflictError>(StatusCodes.Status409Conflict);
        Map<BusinessRuleError>(StatusCodes.Status422UnprocessableEntity,
            static (error, problem) => problem.Extensions["rule"] = error.Rule);
        Map<RateLimitedError>(StatusCodes.Status429TooManyRequests);
        Map<UnavailableError>(StatusCodes.Status503ServiceUnavailable);
        Map<TimeoutError>(StatusCodes.Status504GatewayTimeout);
        Map<AggregateError>(StatusCodes.Status400BadRequest,
            static (error, problem) => problem.Extensions["errors"] = ErrorList(error.Errors));
    }

    /// <summary>
    /// The errors as a JSON array of <c>{ code, message, … }</c>, with each error's own details, so a client can
    /// rebuild every error. A <see cref="JsonElement"/>, not an anonymous type: ASP.NET Core's own source-generated
    /// problem context knows it, so it also serializes with native AOT.
    /// </summary>
    private static JsonElement ErrorList(IReadOnlyList<Error> errors)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
            ErrorDetails.WriteList(writer, errors);

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    /// <summary>Maps <typeparamref name="TError"/> and its subclasses to <paramref name="status"/>.</summary>
    /// <param name="status">The HTTP status code. Keep 5xx for unexpected and transient errors.</param>
    /// <param name="customize">Adds fields to the ProblemDetails for this error type. Must not throw.</param>
    public ResultProblemOptions Map<TError>(int status, Action<TError, ProblemDetails>? customize = null)
        where TError : Error
    {
        _mappings[typeof(TError)] = new ErrorMapping(
            status,
            customize is null ? null : (error, problem) => customize((TError)error, problem));
        _resolved.Clear();
        return this;
    }

    /// <summary>Every status a problem response can have with these mappings, 500 included, in ascending order: for OpenAPI.</summary>
    internal IEnumerable<int> Statuses =>
        _mappings.Values.Select(m => m.Status).Append(StatusCodes.Status500InternalServerError).Distinct().Order();

    internal ErrorMapping Resolve(Error error) => Resolve(error.GetType());

    internal ErrorMapping Resolve(Type errorType) =>
        _resolved.GetOrAdd(errorType, type =>
        {
            for (Type? t = type; t is not null && t != typeof(object); t = t.BaseType)
            {
                if (_mappings.TryGetValue(t, out var mapping))
                    return mapping;
            }

            return ErrorMapping.Unexpected;
        });
}

internal sealed record ErrorMapping(int Status, Action<Error, ProblemDetails>? Customize)
{
    public static readonly ErrorMapping Unexpected = new(StatusCodes.Status500InternalServerError, null);
}
