using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Http = Microsoft.AspNetCore.Http.HttpResults;

namespace Railway.AspNetCore;

/// <summary>
/// Like <c>ToHttpResult()</c>, <c>ToHttpCreated()</c> and <c>ToHttpAccepted()</c>, but typed: the endpoint's return
/// type tells OpenAPI the success response and every problem status, without <c>.Produces…()</c> calls, except for files, redirects and the like.
/// The responses are the same.
/// </summary>
public static class TypedHttpResultExtensions
{
    extension<T>(Result<T> result)
    {
        /// <summary>200 OK with the value, or the problem response for the error; typed for OpenAPI.</summary>
        /// <returns>A <c>Results&lt;Ok&lt;T&gt;, ErrorResult&gt;</c>: ASP.NET Core's <c>Ok&lt;T&gt;</c>, not Railway's.</returns>
        public Results<Http.Ok<T>, ErrorResult> ToTypedHttpResult() =>
            result.Match(
                value => (Results<Http.Ok<T>, ErrorResult>)TypedResults.Ok(value),
                error => new ErrorResult(error));

        /// <summary>
        /// Your own typed response for the value, such as a file or a redirect, or the problem response for the error.
        /// For example <c>ToTypedHttpResult(file => TypedResults.File(file.Content, file.ContentType))</c>. OpenAPI sees the success
        /// response when its type describes itself, such as <c>AcceptedAtRoute&lt;T&gt;</c>. Files and redirects do not: add
        /// <c>.Produces(…)</c> to the endpoint for those.
        /// </summary>
        /// <typeparam name="TOk">The typed result for the green track, such as <c>FileContentHttpResult</c>.</typeparam>
        /// <param name="onOk">Builds the response for the value; only called on the green track.</param>
        public Results<TOk, ErrorResult> ToTypedHttpResult<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.NonPublicMethods)] TOk>(Func<T, TOk> onOk) where TOk : IResult
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return result.Match(
                value => (Results<TOk, ErrorResult>)onOk(value),
                error => new ErrorResult(error));
        }

        /// <summary>201 Created with the value and a Location header built from it, or the problem response; typed for OpenAPI.</summary>
        /// <param name="location">Builds the Location from the value; only called on the green track.</param>
        public Results<Created<T>, ErrorResult> ToTypedHttpCreated(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return result.Match(
                value => (Results<Created<T>, ErrorResult>)TypedResults.Created(location(value), value),
                error => new ErrorResult(error));
        }

        /// <summary>202 Accepted with the value, or the problem response; typed for OpenAPI.</summary>
        public Results<Accepted<T>, ErrorResult> ToTypedHttpAccepted() =>
            result.Match(
                value => (Results<Accepted<T>, ErrorResult>)TypedResults.Accepted((string?)null, value),
                error => new ErrorResult(error));

        /// <summary>202 Accepted with the value and a Location header built from it, such as a status endpoint, or the problem response; typed for OpenAPI.</summary>
        /// <param name="location">Builds the Location from the value; only called on the green track.</param>
        public Results<Accepted<T>, ErrorResult> ToTypedHttpAccepted(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return result.Match(
                value => (Results<Accepted<T>, ErrorResult>)TypedResults.Accepted(location(value), value),
                error => new ErrorResult(error));
        }
    }

    extension(Result result)
    {
        /// <summary>204 No Content, or the problem response for the error; typed for OpenAPI.</summary>
        public Results<NoContent, ErrorResult> ToTypedHttpResult() =>
            result.Match(
                () => (Results<NoContent, ErrorResult>)TypedResults.NoContent(),
                error => new ErrorResult(error));

        /// <summary>Your own typed response on success, such as a redirect, or the problem response for the error. OpenAPI sees the success response when its type describes itself; a redirect does not, so add <c>.Produces(…)</c>.</summary>
        /// <typeparam name="TOk">The typed result for the green track.</typeparam>
        /// <param name="onOk">Builds the response; only called on the green track.</param>
        public Results<TOk, ErrorResult> ToTypedHttpResult<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.NonPublicMethods)] TOk>(Func<TOk> onOk) where TOk : IResult
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return result.Match(
                () => (Results<TOk, ErrorResult>)onOk(),
                error => new ErrorResult(error));
        }

        /// <summary>202 Accepted, optionally with a Location header such as a status endpoint, or the problem response; typed for OpenAPI.</summary>
        /// <param name="location">The Location header, or null for none.</param>
        public Results<Accepted, ErrorResult> ToTypedHttpAccepted(string? location = null) =>
            result.Match(
                () => (Results<Accepted, ErrorResult>)TypedResults.Accepted(location),
                error => new ErrorResult(error));
    }

    extension<T>(Task<Result<T>> task)
    {
        /// <summary>ToTypedHttpResult on an async chain.</summary>
        public async Task<Results<Http.Ok<T>, ErrorResult>> ToTypedHttpResult() =>
            (await task.ConfigureAwait(false)).ToTypedHttpResult();

        /// <summary>ToTypedHttpResult with your own typed response for the value, on an async chain.</summary>
        /// <typeparam name="TOk">The typed result for the green track.</typeparam>
        /// <param name="onOk">Builds the response for the value; only called on the green track.</param>
        public async Task<Results<TOk, ErrorResult>> ToTypedHttpResult<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.NonPublicMethods)] TOk>(Func<T, TOk> onOk) where TOk : IResult
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return (await task.ConfigureAwait(false)).ToTypedHttpResult(onOk);
        }

        /// <summary>ToTypedHttpCreated on an async chain.</summary>
        /// <param name="location">Builds the Location from the value; only called on the green track.</param>
        public async Task<Results<Created<T>, ErrorResult>> ToTypedHttpCreated(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return (await task.ConfigureAwait(false)).ToTypedHttpCreated(location);
        }

        /// <summary>ToTypedHttpAccepted on an async chain.</summary>
        public async Task<Results<Accepted<T>, ErrorResult>> ToTypedHttpAccepted() =>
            (await task.ConfigureAwait(false)).ToTypedHttpAccepted();

        /// <summary>ToTypedHttpAccepted with a Location built from the value, on an async chain.</summary>
        /// <param name="location">Builds the Location from the value; only called on the green track.</param>
        public async Task<Results<Accepted<T>, ErrorResult>> ToTypedHttpAccepted(Func<T, string> location)
        {
            ArgumentNullException.ThrowIfNull(location);
            return (await task.ConfigureAwait(false)).ToTypedHttpAccepted(location);
        }
    }

    extension(Task<Result> task)
    {
        /// <summary>ToTypedHttpResult on an async chain.</summary>
        public async Task<Results<NoContent, ErrorResult>> ToTypedHttpResult() =>
            (await task.ConfigureAwait(false)).ToTypedHttpResult();

        /// <summary>ToTypedHttpResult with your own typed response on success, on an async chain.</summary>
        /// <typeparam name="TOk">The typed result for the green track.</typeparam>
        /// <param name="onOk">Builds the response; only called on the green track.</param>
        public async Task<Results<TOk, ErrorResult>> ToTypedHttpResult<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.NonPublicMethods)] TOk>(Func<TOk> onOk) where TOk : IResult
        {
            ArgumentNullException.ThrowIfNull(onOk);
            return (await task.ConfigureAwait(false)).ToTypedHttpResult(onOk);
        }

        /// <summary>ToTypedHttpAccepted on an async chain.</summary>
        /// <param name="location">The Location header, or null for none.</param>
        public async Task<Results<Accepted, ErrorResult>> ToTypedHttpAccepted(string? location = null) =>
            (await task.ConfigureAwait(false)).ToTypedHttpAccepted(location);
    }
}
