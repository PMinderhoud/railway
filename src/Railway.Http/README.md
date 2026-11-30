# Railway.Http

HttpClient integration for [Railway](https://github.com/PMinderhoud/railway): turn a response into a
`Result`. A success status gives the value; any other status gives the matching `Error`, read from the
ProblemDetails body and the `Retry-After` header.

```csharp
using Railway.Http;

Result<Order> order = await http.GetAsync($"orders/{id}", ct).ToResultAsync(AppJson.Default.Order, ct);
Result saved = await http.PutAsJsonAsync($"orders/{id}", update, ct).ToResultAsync(ct);
```

Requires .NET 11 and the `Railway` package. It does not need ASP.NET Core.

## Status codes

| Status | Error |
| --- | --- |
| 400 | `ValidationError` with the fields from `errors`, or an `AggregateError` for a list of errors |
| 401 | `UnauthorizedError` |
| 403 | `ForbiddenError` |
| 404 | `NotFoundError` |
| 408, 504 | `TimeoutError` |
| 409 | `ConflictError` |
| 422 | `BusinessRuleError`, with the `rule` from the body |
| 429 | `RateLimitedError`, with `RetryAfter` from the header |
| 502, 503 | `UnavailableError`, with `RetryAfter` from the header |
| any other 5xx | `UnexpectedError` |
| any other status | `Error` with the body's `code`, or `http_<status>` |

The message comes from the body's `title`, then `detail`, so errors from a Railway.AspNetCore API come
back as they were sent. On a `Task<HttpResponseMessage>`, a failed connection becomes an
`UnavailableError` and an HttpClient timeout a `TimeoutError`; your own cancellation keeps
propagating. The response is disposed after reading.

Because those errors are transient, a call retries with one line:

```csharp
var order = await Result.RetryAsync(
    ct => http.GetAsync($"orders/{id}", ct).ToResultAsync(AppJson.Default.Order, ct),
    cancellationToken: cancellationToken);
```

## JSON and native AOT

Pass a `JsonTypeInfo<T>` from your `JsonSerializerContext` for native AOT and trimming. The overloads
without one, `ToResultAsync<Order>()`, use reflection with the web defaults and are marked as such.
An empty, `null` or unreadable body on a success status gives an `UnexpectedError`.
