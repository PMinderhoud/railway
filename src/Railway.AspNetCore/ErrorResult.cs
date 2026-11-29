using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Railway.AspNetCore;

/// <summary>Writes an <see cref="Error"/> as a ProblemDetails response.</summary>
public sealed class ErrorResult : IResult
{
    internal const string UnexpectedTitle = "Something went wrong";

    public ErrorResult(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Error = error;
    }

    public Error Error { get; }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var services = httpContext.RequestServices;
        var options = services?.GetService<IOptions<ResultProblemOptions>>()?.Value ?? ResultProblemOptions.Default;
        var mapping = options.Resolve(Error);
        bool unexpected = mapping.Status == StatusCodes.Status500InternalServerError;

        if (unexpected)
        {
            var logger = services?.GetService<ILoggerFactory>()?.CreateLogger<ErrorResult>();
            logger?.LogError((Error as UnexpectedError)?.Exception,
                "Unexpected error {Code}: {Message}", Error.Code, Error.Message);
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
                ((int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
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
            problem, problem.GetType(), (JsonSerializerOptions?)null, "application/problem+json",
            httpContext.RequestAborted).ConfigureAwait(false);
    }
}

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
