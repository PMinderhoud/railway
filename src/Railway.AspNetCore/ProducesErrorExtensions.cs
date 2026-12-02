using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Railway.AspNetCore;

/// <summary>
/// Tells OpenAPI which errors an endpoint can give. Without it, a typed result declares every problem status in
/// the app's <see cref="ResultProblemOptions"/>. It only describes: the responses themselves do not change.
/// </summary>
public static class ProducesErrorExtensions
{
    extension(RouteHandlerBuilder builder)
    {
        /// <summary>
        /// Declares that this endpoint can give a <typeparamref name="TError"/>, with the status from
        /// <see cref="ResultProblemOptions"/>. Call it once per error: only the named errors, and 500 for an
        /// unexpected one, remain. Works on typed and untyped results.
        /// </summary>
        /// <typeparam name="TError">An error the endpoint can give, such as <see cref="NotFoundError"/>.</typeparam>
        /// <example>
        /// <code>
        /// app.MapGet("/orders/{id:guid}", (Guid id, OrderService orders) => orders.FindAsync(id).ToTypedHttpResult())
        ///     .ProducesError&lt;NotFoundError&gt;();
        /// </code>
        /// </example>
        public RouteHandlerBuilder ProducesError<TError>() where TError : Error
        {
            ExpectedErrors.Add(builder, typeof(TError));
            return builder;
        }
    }

    extension(RouteGroupBuilder builder)
    {
        /// <summary>
        /// Declares that every endpoint in this group can give a <typeparamref name="TError"/>, next to the errors
        /// the endpoints name themselves. An endpoint in the group no longer declares the others.
        /// </summary>
        /// <typeparam name="TError">An error every endpoint can give, such as <see cref="UnauthorizedError"/>.</typeparam>
        public RouteGroupBuilder ProducesError<TError>() where TError : Error
        {
            ExpectedErrors.Add(builder, typeof(TError));
            return builder;
        }
    }
}

/// <summary>A problem response Railway declared, so it can tell its own from those the app added.</summary>
internal sealed class ProblemResponseMetadata(int statusCode, Type type) : IProducesResponseTypeMetadata
{
    private static readonly string[] ProblemContentTypes = ["application/problem+json"];

    public int StatusCode => statusCode;

    public Type? Type => type;

    public IEnumerable<string> ContentTypes => ProblemContentTypes;
}

internal sealed record ExpectedErrorMetadata(Type ErrorType);

internal static class ExpectedErrors
{
    internal static void Add(IEndpointConventionBuilder builder, Type errorType)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint => endpoint.Metadata.Add(new ExpectedErrorMetadata(errorType)));
        // Last, so every named error is known, those of the group included. Running it more than once is harmless.
        builder.Finally(Narrow);
    }

    private static void Narrow(EndpointBuilder endpoint)
    {
        var options = endpoint.ApplicationServices.GetService<IOptions<ResultProblemOptions>>()?.Value ?? ResultProblemOptions.Default;
        var errors = endpoint.Metadata.OfType<ExpectedErrorMetadata>().Select(e => e.ErrorType).Append(typeof(UnexpectedError));
        var problems = errors.GroupBy(error => options.Resolve(error).Status).OrderBy(group => group.Key).ToList();

        foreach (var own in endpoint.Metadata.OfType<ProblemResponseMetadata>().ToList())
            endpoint.Metadata.Remove(own);

        // A status the app declared itself, with Produces or ProducesProblem, stays the app's.
        var declared = endpoint.Metadata.OfType<IProducesResponseTypeMetadata>().Select(r => r.StatusCode).ToHashSet();
        foreach (var problem in problems.Where(p => !declared.Contains(p.Key)))
        {
            var type = problem.Any(typeof(ValidationError).IsAssignableFrom) ? typeof(HttpValidationProblemDetails) : typeof(ProblemDetails);
            endpoint.Metadata.Add(new ProblemResponseMetadata(problem.Key, type));
        }
    }
}
