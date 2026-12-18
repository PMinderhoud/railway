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
| `Result<T>.ToHttpAccepted()` / `ToHttpAccepted(value => location)` | 202 Accepted with the value, optionally a Location | problem response |
| `Result.ToHttpAccepted(location)` | 202 Accepted, optionally a Location | problem response |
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

### Typed results for OpenAPI

`ToHttpResult()` returns a plain `IResult`, so OpenAPI does not know what the endpoint answers. The
typed variants give the same responses, with a return type that describes them:

| Method | Returns |
| --- | --- |
| `Result<T>.ToTypedHttpResult()` | `Results<Ok<T>, ErrorResult>` |
| `Result.ToTypedHttpResult()` | `Results<NoContent, ErrorResult>` |
| `Result<T>.ToTypedHttpCreated(value => location)` | `Results<Created<T>, ErrorResult>` |
| `Result<T>.ToTypedHttpAccepted()` / `ToTypedHttpAccepted(value => location)` | `Results<Accepted<T>, ErrorResult>` |
| `Result.ToTypedHttpAccepted(location)` | `Results<Accepted, ErrorResult>` |
| `Result<T>.ToTypedHttpResult(value => TypedResults.…)` | `Results<TOk, ErrorResult>`, with the type your lambda returns |
| `Result.ToTypedHttpResult(() => TypedResults.…)` | `Results<TOk, ErrorResult>` |

```csharp
app.MapGet("/orders/{id:guid}", (Guid id, OrderService orders) =>
    orders.FindAsync(id).ToTypedHttpResult());     // OpenAPI: 200 with an OrderDto, and the problem statuses

app.MapGet("/orders/{id:guid}/export", (Guid id, OrderService orders) =>
    orders.ExportAsync(id).ToTypedHttpResult(file => TypedResults.File(file.Content, "text/csv", file.Name)))
    .Produces(200, contentType: "text/csv");      // a file does not describe itself to OpenAPI
```

The last form takes any other response. Pass a `TypedResults.…` call, not a `Results.…` one, so OpenAPI
can see its type. That works for types that carry metadata, such as `AcceptedAtRoute<T>`,
`CreatedAtRoute<T>` and `JsonHttpResult<T>`. A file, a redirect, plain content or a bare status code
carries none, so OpenAPI shows only the problem responses until you add `.Produces(…)`.

`ErrorResult` declares a problem response for every status in your `ResultProblemOptions`, your own
mappings included: a validation problem for 400, a ProblemDetails for the others. The problem responses need
no `.Produces…()` calls. The `Ok<T>` in the return type is ASP.NET Core's, from
`Microsoft.AspNetCore.Http.HttpResults`; when you write the type out next to `using Railway;`, qualify
it, because Railway has an `Ok<T>` too.

### Only the errors an endpoint can give

`ProducesError<TError>()` narrows that list. Call it once per error; the status comes from
`ResultProblemOptions`, and 500 always stays, because an unexpected error is always possible:

```csharp
var orders = app.MapGroup("/orders").ProducesError<UnauthorizedError>();     // every endpoint in the group

orders.MapGet("/{id:guid}", (Guid id, OrderService service) =>
    service.FindAsync(id).ToTypedHttpResult())
    .ProducesError<NotFoundError>();                                         // OpenAPI: 200, 401, 404, 500
```

- **On a group**, it adds to what the endpoints name themselves, and it narrows every endpoint in the group.
- **On an untyped `ToHttpResult()`**, it declares the problem responses, which OpenAPI otherwise does not see.
- **A status you declare yourself**, with `.Produces(…)` or `.ProducesProblem(…)`, is kept.
- **It only describes.** An error you did not name still gets its normal response.

With native AOT, the values you return must be in your app's `JsonSerializerContext`, as for every
minimal API endpoint. The problem response itself needs nothing extra.

## The problem response

Every response carries the error's `code`; a `ValidationError` adds its fields as `errors`, a
`BusinessRuleError` adds its `rule`, and a `NotFoundError` adds its `resource`, `id` and `idType`:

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
- **The id of a `NotFoundError` goes as text**, with `idType` saying what it was: `int`, `long`, `guid`
  or `string`. Any other type goes as its text, with `idType` `string`. For a strongly-typed id, such as
  `record struct OrderId(Guid Value)`, pass the underlying value: `new NotFoundError("Order", id.Value)`.
  [Railway.Http](http.md) turns the id back into an `int`, `long` or `Guid`.

### An AggregateError

An `AggregateError` lists each error under `errors`, with its `code`, its `message` and the same details
a response for that error alone has: `fields`, `rule`, `resource`, `id` and `idType`, and `retryAfter` in
seconds. An `AggregateError` inside it lists its own `errors`. So a form whose fields and rule both fail
keeps every field message:

```json
{
  "title": "One or more fields are invalid; The customer is blocked",
  "status": 400,
  "errors": [
    { "code": "validation", "message": "One or more fields are invalid",
      "fields": { "email": [ "Email address is not valid" ] } },
    { "code": "business_rule", "message": "The customer is blocked", "rule": "customer.blocked" }
  ],
  "code": "multiple"
}
```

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
