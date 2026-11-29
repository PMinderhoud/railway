using Microsoft.AspNetCore.Http;

namespace Railway.AspNetCore;

/// <summary>
/// Ends a chain as an HTTP response: the value on the green track, a ProblemDetails response through
/// <c>ToHttpProblem()</c> on the red track. For any other response, use <c>Match</c>.
/// </summary>
public static class ResultHttpExtensions
{
    extension<T>(Result<T> result)
    {
        /// <summary>200 OK with the value, or the problem response for the error.</summary>
        public IResult ToHttpResult() =>
            result.Match(value => Results.Ok(value), error => error.ToHttpProblem());

        /// <summary>
        /// 201 Created with the value and a Location header built from it, or the problem response
        /// for the error. For example <c>ToHttpCreated(order => $"/orders/{order.Id}")</c>.
        /// </summary>
        public IResult ToHttpCreated(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return result.Match(value => Results.Created(location(value), value), error => error.ToHttpProblem());
        }
    }

    extension(Result result)
    {
        /// <summary>204 No Content, or the problem response for the error.</summary>
        public IResult ToHttpResult() =>
            result.Match(() => Results.NoContent(), error => error.ToHttpProblem());
    }

    extension<T>(Task<Result<T>> task)
    {
        /// <summary>ToHttpResult on an async chain.</summary>
        public async Task<IResult> ToHttpResult() =>
            (await task.ConfigureAwait(false)).ToHttpResult();

        /// <summary>ToHttpCreated on an async chain.</summary>
        public async Task<IResult> ToHttpCreated(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return (await task.ConfigureAwait(false)).ToHttpCreated(location);
        }
    }

    extension(Task<Result> task)
    {
        /// <summary>ToHttpResult on an async chain.</summary>
        public async Task<IResult> ToHttpResult() =>
            (await task.ConfigureAwait(false)).ToHttpResult();
    }
}
