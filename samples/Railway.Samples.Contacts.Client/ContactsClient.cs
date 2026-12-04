using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Railway;
using Railway.Http;

namespace Railway.Samples.Contacts.Client;

/// <summary>What the API returns. The client keeps its own copy of the contract.</summary>
public sealed record ContactSummary(Guid Id, string FullName, string Email);

/// <summary>What the API accepts to create a contact.</summary>
public sealed record CreateContact(string? FirstName, string? LastName, string? Email);

/// <summary>What the API accepts to change a contact: leave a field Unset to keep it, set it to null to clear it.</summary>
public sealed record ContactPatch(Optional<string?> FirstName = default, Optional<string?> LastName = default, Optional<string?> Email = default);

/// <summary>Source-generated JSON, so the client also works with native AOT.</summary>
[JsonSerializable(typeof(ContactSummary))]
[JsonSerializable(typeof(CreateContact))]
[JsonSerializable(typeof(ContactPatch))]
[JsonSerializable(typeof(string))]   // a source-generated context does not look inside an Optional
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
public sealed partial class ClientJson : JsonSerializerContext;

/// <summary>
/// Every call returns a <see cref="Result"/>: the value, or the error the API sent, as the same error type the
/// API used. A failed connection or a timeout is an error too, never an exception.
/// </summary>
public sealed class ContactsClient(HttpClient http, RetryOptions retry)
{
    /// <summary>The longest one attempt may take; a slower one becomes a TimeoutError and is retried.</summary>
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// A read is safe to repeat, so it is retried while it fails with a transient error, such as a 503 or a
    /// connection that cannot be made. Each attempt gets its own time limit.
    /// </summary>
    public Task<Result<ContactSummary>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Result.RetryAsync(
            attempt => Result.TimeoutAsync(
                token => http.GetAsync($"contacts/{id}", token).ToResultAsync(ClientJson.Default.ContactSummary, token),
                AttemptTimeout,
                attempt),
            retry,
            cancellationToken);

    /// <summary>
    /// A create is not retried: when the connection drops after the API saved the contact, a second attempt
    /// would create it twice. The caller decides what to do with an <see cref="UnavailableError"/>.
    /// </summary>
    public Task<Result<ContactSummary>> CreateAsync(CreateContact command, CancellationToken cancellationToken) =>
        http.PostAsJsonAsync("contacts", command, ClientJson.Default.CreateContact, cancellationToken)
            .ToResultAsync(ClientJson.Default.ContactSummary, cancellationToken);

    /// <summary>
    /// The JSON contract for a PATCH, from options with <c>WithOptionalSupport()</c>: an Unset field is left out of the
    /// body, so the API keeps its value. <c>ClientJson.Default.ContactPatch</c> directly would throw on an Unset field,
    /// and analyzer ROP004 warns about that.
    /// </summary>
    private static readonly JsonTypeInfo<ContactPatch> PatchJson =
        new JsonSerializerOptions { TypeInfoResolver = ClientJson.Default }.WithOptionalSupport().GetTypeInfo<ContactPatch>();

    /// <summary>Changes only the fields that are set in <paramref name="patch"/>. Not retried, like a create.</summary>
    public Task<Result<ContactSummary>> UpdateAsync(Guid id, ContactPatch patch, CancellationToken cancellationToken) =>
        http.PatchAsJsonAsync($"contacts/{id}", patch, PatchJson, cancellationToken)
            .ToResultAsync(ClientJson.Default.ContactSummary, cancellationToken);
}

/// <summary>
/// Simulated trouble, for <c>--flaky</c> only: the first requests get a 503 with Retry-After, the way an
/// overloaded API answers, so the retry is visible. Not something to copy into an app.
/// </summary>
public sealed class FlakyHandler(int failures) : DelegatingHandler(new SocketsHttpHandler())
{
    private int _remaining = failures;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Interlocked.Decrement(ref _remaining) < 0)
            return base.SendAsync(request, cancellationToken);

        var busy = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request };
        busy.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        return Task.FromResult(busy);
    }
}
