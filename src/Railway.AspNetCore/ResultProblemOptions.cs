using System.Collections.Concurrent;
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

    /// <summary>The standard mappings, used when the app did not call <c>AddResultProblems</c>.</summary>
    public static ResultProblemOptions Default { get; } = new();

    public ResultProblemOptions()
    {
        Map<ValidationError>(StatusCodes.Status400BadRequest);
        Map<UnauthorizedError>(StatusCodes.Status401Unauthorized);
        Map<ForbiddenError>(StatusCodes.Status403Forbidden);
        Map<NotFoundError>(StatusCodes.Status404NotFound);
        Map<ConflictError>(StatusCodes.Status409Conflict);
        Map<BusinessRuleError>(StatusCodes.Status422UnprocessableEntity,
            static (error, problem) => problem.Extensions["rule"] = error.Rule);
        Map<RateLimitedError>(StatusCodes.Status429TooManyRequests);
        Map<UnavailableError>(StatusCodes.Status503ServiceUnavailable);
        Map<TimeoutError>(StatusCodes.Status504GatewayTimeout);
        Map<AggregateError>(StatusCodes.Status400BadRequest,
            static (error, problem) => problem.Extensions["errors"] =
                error.Errors.Select(e => new { code = e.Code, message = e.Message }).ToArray());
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

    internal ErrorMapping Resolve(Error error) =>
        _resolved.GetOrAdd(error.GetType(), type =>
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
