using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Railway.Http;

/// <summary>
/// Turns an HTTP response into a <see cref="Result"/>: a success status gives the value, any other status
/// gives the matching <see cref="Error"/>, read from the ProblemDetails body and the Retry-After header.
/// On a <c>Task&lt;HttpResponseMessage&gt;</c>, a failed connection becomes an <see cref="UnavailableError"/>
/// and an HttpClient timeout a <see cref="TimeoutError"/>, so both can be retried with <c>Result.RetryAsync</c>.
/// </summary>
public static class HttpResultExtensions
{
    private const string ReflectionMessage =
        "Reads JSON with reflection. For native AOT or trimming, pass a JsonTypeInfo<T> from a JsonSerializerContext.";

    extension(HttpResponseMessage response)
    {
        /// <summary>The value from the JSON body on a success status, or the error for any other status.</summary>
        /// <param name="typeInfo">The JSON contract for the value, from your <c>JsonSerializerContext</c>; works with native AOT.</param>
        /// <param name="cancellationToken">Cancels reading the body.</param>
        /// <returns>The value, or the error for the status; an <see cref="UnexpectedError"/> when the body is empty, null or not valid JSON.</returns>
        public async Task<Result<T>> ToResultAsync<T>(JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(response);
            ArgumentNullException.ThrowIfNull(typeInfo);
            if (!response.IsSuccessStatusCode)
                return new Result<T>(await HttpErrors.FromResponseAsync(response, cancellationToken).ConfigureAwait(false));
            return await HttpErrors.ReadValueAsync(
                ct => response.Content.ReadFromJsonAsync(typeInfo, ct), cancellationToken).ConfigureAwait(false);
        }

        /// <summary>The value from the JSON body on a success status, or the error for any other status. Uses the web JSON defaults.</summary>
        /// <param name="cancellationToken">Cancels reading the body.</param>
        /// <returns>The value, or the error for the status; an <see cref="UnexpectedError"/> when the body is empty, null or not valid JSON.</returns>
        [RequiresUnreferencedCode(ReflectionMessage)]
        [RequiresDynamicCode(ReflectionMessage)]
        public Task<Result<T>> ToResultAsync<T>(CancellationToken cancellationToken = default) =>
            response.ToResultAsync<T>((JsonSerializerOptions?)null, cancellationToken);

        /// <summary>The value from the JSON body on a success status, or the error for any other status.</summary>
        /// <param name="options">The JSON options; the web defaults when null.</param>
        /// <param name="cancellationToken">Cancels reading the body.</param>
        /// <returns>The value, or the error for the status; an <see cref="UnexpectedError"/> when the body is empty, null or not valid JSON.</returns>
        [RequiresUnreferencedCode(ReflectionMessage)]
        [RequiresDynamicCode(ReflectionMessage)]
        public async Task<Result<T>> ToResultAsync<T>(JsonSerializerOptions? options, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(response);
            if (!response.IsSuccessStatusCode)
                return new Result<T>(await HttpErrors.FromResponseAsync(response, cancellationToken).ConfigureAwait(false));
            return await HttpErrors.ReadValueAsync(
                ct => response.Content.ReadFromJsonAsync<T>(options, ct), cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Success on a success status, whatever the body; the error for any other status.</summary>
        /// <param name="cancellationToken">Cancels reading an error body.</param>
        public async Task<Result> ToResultAsync(CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(response);
            return response.IsSuccessStatusCode
                ? Result.Success
                : new Result(await HttpErrors.FromResponseAsync(response, cancellationToken).ConfigureAwait(false));
        }
    }

    extension(Task<HttpResponseMessage> request)
    {
        /// <summary>
        /// Awaits the request and reads the response like <c>HttpResponseMessage.ToResultAsync</c>, then
        /// disposes it. A failed connection becomes an <see cref="UnavailableError"/>, an HttpClient timeout a
        /// <see cref="TimeoutError"/>; your own cancellation keeps propagating.
        /// </summary>
        /// <example>
        /// <code>
        /// Result&lt;Order&gt; order = await http.GetAsync($"orders/{id}", ct).ToResultAsync(AppJson.Default.Order, ct);
        /// </code>
        /// </example>
        public async Task<Result<T>> ToResultAsync<T>(JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(typeInfo);
            var (response, error) = await HttpErrors.SendAsync(request).ConfigureAwait(false);
            if (error is not null)
                return new Result<T>(error);
            using (response)
                return await response!.ToResultAsync(typeInfo, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>ToResultAsync on a request, with the web JSON defaults; see the <c>JsonTypeInfo</c> overload for AOT.</summary>
        [RequiresUnreferencedCode(ReflectionMessage)]
        [RequiresDynamicCode(ReflectionMessage)]
        public Task<Result<T>> ToResultAsync<T>(CancellationToken cancellationToken = default) =>
            request.ToResultAsync<T>((JsonSerializerOptions?)null, cancellationToken);

        /// <summary>ToResultAsync on a request, with your JSON options; see the <c>JsonTypeInfo</c> overload for AOT.</summary>
        [RequiresUnreferencedCode(ReflectionMessage)]
        [RequiresDynamicCode(ReflectionMessage)]
        public async Task<Result<T>> ToResultAsync<T>(JsonSerializerOptions? options, CancellationToken cancellationToken = default)
        {
            var (response, error) = await HttpErrors.SendAsync(request).ConfigureAwait(false);
            if (error is not null)
                return new Result<T>(error);
            using (response)
                return await response!.ToResultAsync<T>(options, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>ToResultAsync without a value on a request, such as a DELETE.</summary>
        public async Task<Result> ToResultAsync(CancellationToken cancellationToken = default)
        {
            var (response, error) = await HttpErrors.SendAsync(request).ConfigureAwait(false);
            if (error is not null)
                return new Result(error);
            using (response)
                return await response!.ToResultAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
