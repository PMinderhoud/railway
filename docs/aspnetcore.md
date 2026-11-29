# ASP.NET Core

The `Railway.AspNetCore` package turns results into HTTP responses: the value on the green track, a
ProblemDetails response on the red track.

## Setup

```csharp
builder.Services.AddProblemDetails();     // optional, adds type and traceId to problem responses
builder.Services.AddResultProblems();     // optional, only needed to change status codes
```

Without `AddResultProblems()`, the [standard mappings](errors.md#standard-errors) apply.

## Ending an endpoint

End the chain with one of these; each also works on a `Task<Result…>`, so the endpoint can return the
chain directly:

| Method | Green track | Red track |
| --- | --- | --- |
| `Result<T>.ToHttpResult()` | 200 OK with the value | problem response |
| `Result.ToHttpResult()` | 204 No Content | problem response |
| `Result<T>.ToHttpCreated(value => location)` | 201 Created with the value and a Location header | problem response |
| `Result<T>.ToHttpResult(value => …)` | your own response for the value | problem response |
| `Result.ToHttpResult(() => …)` | your own response, such as 202 Accepted | problem response |

```csharp
app.MapGet("/orders/{id:guid}", (Guid id, OrderService orders) =>
    orders.FindAsync(id).ToHttpResult());

app.MapPost("/orders", (CreateOrder command, OrderService orders) =>
    orders.CreateAsync(command).ToHttpCreated(order => $"/orders/{order.Id}"));

app.MapGet("/orders/{id:guid}/export", (Guid id, OrderService orders) =>
    orders.ExportAsync(id).ToHttpResult(file => Results.File(file.Content, "text/csv", file.Name)));
```

For a different response on the red track as well, use `Match` and `error.ToHttpProblem()` yourself.

With native AOT, the values you return must be in your app's `JsonSerializerContext`, as for every
minimal API endpoint. The problem response itself needs nothing extra.

## The problem response

Every response carries the error's `code`; a `ValidationError` adds its fields as `errors`, a
`BusinessRuleError` adds its `rule`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more fields are invalid",
  "status": 400,
  "errors": {
    "lastName": [ "Last name is required" ],
    "email": [ "Email address is not valid" ]
  },
  "code": "validation",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

- With `AddProblemDetails()`, the response goes through the same pipeline as ASP.NET Core's own
  errors, so `type`, `traceId` and anything you set in `CustomizeProblemDetails` apply.
- **500 is logged and hidden**: the error, and the exception of an `UnexpectedError`, go to the log;
  the response only says "Something went wrong".
- `RetryAfter` on `UnavailableError` and `RateLimitedError` becomes a `Retry-After` header.

## Status codes

```csharp
builder.Services.AddResultProblems(options =>
{
    options.Map<PaymentDeclinedError>(StatusCodes.Status402PaymentRequired);
    options.Map<QuotaExceededError>(StatusCodes.Status429TooManyRequests,
        (error, problem) => problem.Extensions["quota"] = error.Limit);
});
```

- **The most specific registration wins.** The lookup walks from the error's own type up through its
  base types, so a subclass of a standard error gets that error's status unless it is registered
  itself.
- **Standard errors can be overridden**: `options.Map<NotFoundError>(StatusCodes.Status410Gone)`.
- **The second argument adds fields** to the problem response for that error type. It runs while the
  response is written, so it must not throw.
- **Keep 5xx for unexpected and transient errors.** An error that derives directly from `Error` and is
  not registered maps to 500, and its message is hidden.
