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
        /// Your own response for the value, such as a file, a redirect or 202 Accepted, or the problem
        /// response for the error. For example <c>ToHttpResult(file => Results.File(file.Content, file.ContentType))</c>.
        /// </summary>
        /// <param name="onOk">Builds the response for the value; only called on the green track.</param>
        public IResult ToHttpResult(Func<T, IResult> onOk)
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return result.Match(onOk, error => error.ToHttpProblem());
        }

        /// <summary>
        /// 201 Created with the value and a Location header built from it, or the problem response
        /// for the error. For example <c>ToHttpCreated(order => $"/orders/{order.Id}")</c>.
        /// </summary>
        public IResult ToHttpCreated(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return result.Match(value => Results.Created(location(value), value), error => error.ToHttpProblem());
        }

        /// <summary>202 Accepted with the value, for work that goes on after the response, or the problem response for the error.</summary>
        public IResult ToHttpAccepted() =>
            result.Match(value => Results.Accepted(value: value), error => error.ToHttpProblem());

        /// <summary>
        /// 202 Accepted with the value and a Location header built from it, such as a status endpoint, or the
        /// problem response for the error. For example <c>ToHttpAccepted(job => $"/jobs/{job.Id}")</c>.
        /// </summary>
        /// <param name="location">Builds the Location from the value; only called on the green track.</param>
        public IResult ToHttpAccepted(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return result.Match(value => Results.Accepted(location(value), value), error => error.ToHttpProblem());
        }
    }

    extension(Result result)
    {
        /// <summary>204 No Content, or the problem response for the error.</summary>
        public IResult ToHttpResult() =>
            result.Match(() => Results.NoContent(), error => error.ToHttpProblem());

        /// <summary>Your own response on success, such as 202 Accepted or a redirect, or the problem response for the error.</summary>
        /// <param name="onOk">Builds the response; only called on the green track.</param>
        public IResult ToHttpResult(Func<IResult> onOk)
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return result.Match(onOk, error => error.ToHttpProblem());
        }

        /// <summary>202 Accepted, optionally with a Location header such as a status endpoint, or the problem response for the error.</summary>
        /// <param name="location">The Location header, or null for none.</param>
        public IResult ToHttpAccepted(string? location = null) =>
            result.Match(() => Results.Accepted(location), error => error.ToHttpProblem());
    }

    extension<T>(Task<Result<T>> task)
    {
        /// <summary>ToHttpResult on an async chain.</summary>
        public async Task<IResult> ToHttpResult() =>
            (await task.ConfigureAwait(false)).ToHttpResult();

        /// <summary>ToHttpResult with your own response for the value, on an async chain.</summary>
        public async Task<IResult> ToHttpResult(Func<T, IResult> onOk)
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return (await task.ConfigureAwait(false)).ToHttpResult(onOk);
        }

        /// <summary>ToHttpCreated on an async chain.</summary>
        public async Task<IResult> ToHttpCreated(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return (await task.ConfigureAwait(false)).ToHttpCreated(location);
        }

        /// <summary>ToHttpAccepted on an async chain.</summary>
        public async Task<IResult> ToHttpAccepted() =>
            (await task.ConfigureAwait(false)).ToHttpAccepted();

        /// <summary>ToHttpAccepted with a Location built from the value, on an async chain.</summary>
        public async Task<IResult> ToHttpAccepted(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return (await task.ConfigureAwait(false)).ToHttpAccepted(location);
        }
    }

    extension(Task<Result> task)
    {
        /// <summary>ToHttpResult on an async chain.</summary>
        public async Task<IResult> ToHttpResult() =>
            (await task.ConfigureAwait(false)).ToHttpResult();

        /// <summary>ToHttpResult with your own response on success, on an async chain.</summary>
        public async Task<IResult> ToHttpResult(Func<IResult> onOk)
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return (await task.ConfigureAwait(false)).ToHttpResult(onOk);
        }

        /// <summary>ToHttpAccepted on an async chain.</summary>
        /// <param name="location">The Location header, or null for none.</param>
        public async Task<IResult> ToHttpAccepted(string? location = null) =>
            (await task.ConfigureAwait(false)).ToHttpAccepted(location);
    }
}
