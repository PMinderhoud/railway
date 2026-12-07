using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Railway.AspNetCore;

/// <summary>
/// Writes an <see cref="Error"/> as a ProblemDetails response. As part of a typed result, such as
/// <c>Results&lt;Ok&lt;T&gt;, ErrorResult&gt;</c>, it tells OpenAPI every problem status the app's
/// <see cref="ResultProblemOptions"/> can produce.
/// </summary>
public sealed class ErrorResult : IResult, IEndpointMetadataProvider
{
    internal const string UnexpectedTitle = "Something went wrong";

    /// <summary>The problem response for <paramref name="error"/>. Usually made by <c>error.ToHttpProblem()</c>.</summary>
    /// <param name="error">The error to answer with.</param>
    public ErrorResult(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Error = error;
    }

    /// <summary>The error this response is for.</summary>
    public Error Error { get; }

    /// <summary>
    /// Adds a problem response for every status in the app's <see cref="ResultProblemOptions"/>, your own
    /// mappings included: a validation problem for 400, a ProblemDetails for the others.
    /// Narrow the list with <c>ProducesError&lt;TError&gt;()</c> on the endpoint.
    /// </summary>
    /// <param name="method">The endpoint's method; not used.</param>
    /// <param name="builder">The endpoint the metadata is added to.</param>
    public static void PopulateMetadata(System.Reflection.MethodInfo method, EndpointBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = builder.ApplicationServices.GetService<IOptions<ResultProblemOptions>>()?.Value ?? ResultProblemOptions.Default;
        foreach (int status in options.Statuses)
        {
            var type = status == StatusCodes.Status400BadRequest ? typeof(HttpValidationProblemDetails) : typeof(ProblemDetails);
            builder.Metadata.Add(new ProblemResponseMetadata(status, type));
        }
    }

    /// <summary>
    /// Writes the response: the status from <see cref="ResultProblemOptions"/>, a ProblemDetails body with the error's
    /// code, and a Retry-After header when the error has one. An unexpected error is logged, and its message hidden.
    /// </summary>
    /// <param name="httpContext">The request to answer.</param>
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var services = httpContext.RequestServices;
        var options = services?.GetService<IOptions<ResultProblemOptions>>()?.Value ?? ResultProblemOptions.Default;
        var mapping = options.Resolve(Error);
        var failures = ServerFailures(Error, options).ToList();
        if (failures.Count > 0)
            mapping = ErrorMapping.Unexpected;   // a server failure inside an AggregateError is not the client's fault
        bool unexpected = mapping.Status == StatusCodes.Status500InternalServerError;

        if (unexpected)
        {
            var logger = services?.GetService<ILoggerFactory>()?.CreateLogger<ErrorResult>();
            foreach (var failure in failures.Count > 0 ? failures : [Error])
            {
                logger?.LogError((failure as UnexpectedError)?.Exception,
                    "Unexpected error {Code}: {Message}", failure.Code, failure.Message);
            }
        }

        TimeSpan? retryAfter = Error switch
        {
            UnavailableError e => e.RetryAfter,
            RateLimitedError e => e.RetryAfter,
            _ => null,
        };
        if (retryAfter is { } wait)
        {
            httpContext.Response.Headers.RetryAfter =
                ((long)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        ProblemDetails problem = Error is ValidationError validation
            ? new HttpValidationProblemDetails(validation.Fields.ToDictionary(f => f.Key, f => f.Value))
            : new ProblemDetails();

        problem.Status = mapping.Status;
        problem.Title = unexpected ? UnexpectedTitle : Error.Message;
        problem.Extensions["code"] = Error.Code;
        mapping.Customize?.Invoke(Error, problem);

        httpContext.Response.StatusCode = mapping.Status;

        var writer = services?.GetService<IProblemDetailsService>();
        if (writer is not null
            && await writer.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem }).ConfigureAwait(false))
        {
            return;
        }

        await httpContext.Response.WriteAsJsonAsync(
            problem, ProblemTypeInfo(services, problem.GetType()), "application/problem+json",
            httpContext.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// The JSON contract for the problem, without reflection, so it works with native AOT: the app's own
    /// JSON options when they know the type (so fields added through Customize use the app's contracts),
    /// otherwise the library's source-generated one.
    /// </summary>
    // The errors that map to 500: the error itself, or any inside an AggregateError, at any depth.
    private static IEnumerable<Error> ServerFailures(Error error, ResultProblemOptions options) =>
        error is AggregateError aggregate
            ? aggregate.Errors.SelectMany(inner => ServerFailures(inner, options))
            : options.Resolve(error).Status == StatusCodes.Status500InternalServerError ? [error] : [];

    private static JsonTypeInfo ProblemTypeInfo(IServiceProvider? services, Type type)
    {
        var appOptions = services?.GetService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()?.Value.SerializerOptions;
        if (appOptions?.TypeInfoResolver is not null && appOptions.TryGetTypeInfo(type, out var appTypeInfo))
            return appTypeInfo;
        return ProblemJsonContext.Default.GetTypeInfo(type)
            ?? throw new InvalidOperationException($"No JSON contract for {type}.");
    }
}

/// <summary>Source-generated JSON contracts for the problem responses, for native AOT.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ProblemDetails))]
[JsonSerializable(typeof(HttpValidationProblemDetails))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class ProblemJsonContext : JsonSerializerContext;

/// <summary>Turns errors into HTTP responses.</summary>
public static class ErrorHttpExtensions
{
    extension(Error error)
    {
        /// <summary>A ProblemDetails response for this error, with the status from <see cref="ResultProblemOptions"/>.</summary>
        public IResult ToHttpProblem() => new ErrorResult(error);
    }
}

/// <summary>Registers the error-to-status mappings.</summary>
public static class ResultProblemServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Registers <see cref="ResultProblemOptions"/>, starting from the standard mappings.</summary>
        public IServiceCollection AddResultProblems(Action<ResultProblemOptions>? configure = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            var builder = services.AddOptions<ResultProblemOptions>();
            if (configure is not null)
                builder.Configure(configure);
            return services;
        }
    }
}
