# HttpClient

The `Railway.Http` package turns an HTTP response into a `Result`: the value on a success status, the
matching `Error` on any other. It is the other side of [ASP.NET Core](aspnetcore.md): an error sent
with `ToHttpProblem()` comes back as the same error type, with its message, fields, rule and
`RetryAfter`. It does not need ASP.NET Core, so it fits a console app, a worker or a MAUI app too.

```bash
dotnet add package Railway.Http
```

## Calling an API

Call `ToResultAsync` on the request, so a failed connection becomes an error too:

```csharp
using Railway.Http;

Result<Order> order = await http.GetAsync($"orders/{id}", ct)
    .ToResultAsync(AppJson.Default.Order, ct);         // the value, or the error for the status

Result deleted = await http.DeleteAsync($"orders/{id}", ct)
    .ToResultAsync(ct);                                // success, or the error for the status
```

| Overload | Reads the body with |
| --- | --- |
| `ToResultAsync(AppJson.Default.Order)` | your `JsonSerializerContext`; works with native AOT |
| `ToResultAsync<Order>()` | reflection with the web JSON defaults; marked as not AOT-safe |
| `ToResultAsync<Order>(options)` | reflection with your `JsonSerializerOptions` |
| `ToResultAsync()` | nothing: success or the error, for a request without a value |

Each works on a `Task<HttpResponseMessage>`, which it awaits and then disposes, and on an
`HttpResponseMessage` you already have, which stays yours to dispose. An empty, `null` or unreadable
body on a success status gives an `UnexpectedError`.

## Status codes

| Status | Error |
| --- | --- |
| 400 | `ValidationError` with the fields from `errors`, or an `AggregateError` for a list of errors |
| 401 | `UnauthorizedError` |
| 403 | `ForbiddenError` |
| 404 | `NotFoundError` with the `resource` and `id` from the body, or named after the requested path |
| 408, 504 | `TimeoutError` |
| 409 | `ConflictError` |
| 422 | `BusinessRuleError`, with the `rule` from the body |
| 429 | `RateLimitedError`, with `RetryAfter` from the header |
| 502, 503 | `UnavailableError`, with `RetryAfter` from the header |
| any other 5xx | `UnexpectedError` |
| any other status | `Error` with the body's `code`, or `http_<status>` |

In an `AggregateError`, each error comes back as its own type by its `code`, with its details: the
fields of a `ValidationError`, the rule of a `BusinessRuleError`, the `RetryAfter` of an
`UnavailableError` or `RateLimitedError`, and the resource and id of a `NotFoundError`. An unknown code
becomes a plain `Error`. So `IsTransient` and retries work as on the server, and `RailwayValidator` shows
each field message under its field.

A `NotFoundError`'s id comes back as the type its `idType` names: `int`, `long` or `Guid`. An id that does
not fit that type, or comes without one, stays a `string`.

The message comes from the problem body's `title`, then `detail`; without a body, each error keeps its
standard message. On a request:

- **A failed connection** becomes an `UnavailableError`, also when it drops while the body is being read.
  An error response whose body is lost keeps its status, so it still gives its own error.
- **An HttpClient timeout** becomes a `TimeoutError`.
- **Your own cancellation** keeps propagating, as everywhere in Railway.

## Retrying

The errors for 408, 429, 502, 503, 504, a failed connection and a timeout are all transient, so
[`Result.RetryAsync`](methods.md#retrying) retries them, waiting for `Retry-After` when the API sends one:

```csharp
var order = await Result.RetryAsync(
    ct => http.GetAsync($"orders/{id}", ct).ToResultAsync(AppJson.Default.Order, ct),
    cancellationToken: cancellationToken);
```

Add [`Result.TimeoutAsync`](methods.md#time-limits) inside it for a limit per attempt.

The [client sample](../samples/Railway.Samples.Contacts.Client) does this against a real API, with a
time limit per attempt, and shows why it does not retry a create.

In a Blazor app, [`RailwayValidator`](blazor.md) shows the error in the form: a `ValidationError` from a
400 puts each message under its input.
