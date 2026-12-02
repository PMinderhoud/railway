# Railway.AspNetCore

ASP.NET Core integration for [Railway](https://github.com/PMinderhoud/railway): end a chain as an
HTTP response. The value on the green track becomes 200, 201 or 204; an error on the red track becomes
a ProblemDetails response with the right status code.

```csharp
using Railway.AspNetCore;

builder.Services.AddProblemDetails();
builder.Services.AddResultProblems();

app.MapGet("/orders/{id:guid}", (Guid id, OrderService orders) =>
    orders.FindAsync(id).ToHttpResult());                  // 200 with the order, or 404 / 400 / ...

app.MapPost("/orders", (CreateOrder command, OrderService orders) =>
    orders.CreateAsync(command).ToHttpCreated(order => $"/orders/{order.Id}"));
```

Requires .NET 11 and the `Railway` package.

## What's in this package

| Method | Green track | Red track |
| --- | --- | --- |
| `Result<T>.ToHttpResult()` | 200 OK with the value | problem response |
| `Result.ToHttpResult()` | 204 No Content | problem response |
| `Result<T>.ToHttpCreated(value => location)` | 201 Created with a Location header | problem response |
| `ToHttpAccepted(…)` | 202 Accepted, optionally with a Location header | problem response |
| `ToHttpResult(value => …)` | your own response | problem response |
| `ToTypedHttpResult(…)` / `ToTypedHttpCreated(…)` / `ToTypedHttpAccepted(…)` | the same, typed | the same, typed: OpenAPI sees every status, or only those you name with `.ProducesError<NotFoundError>()` |
| `error.ToHttpProblem()` | | problem response, for use in `Match` |

- Every standard error has a status: `ValidationError` 400 with its fields, `NotFoundError` 404,
  `BusinessRuleError` 422 with its rule, and so on.
- `AddResultProblems(options => options.Map<MyError>(402))` registers your own; subclasses of a
  standard error inherit its status.
- Unexpected errors are logged and answered with a generic 500, so internal messages never reach the
  client.

## Documentation

- [ASP.NET Core guide](https://github.com/PMinderhoud/railway/blob/main/docs/aspnetcore.md)
- [Errors and their status codes](https://github.com/PMinderhoud/railway/blob/main/docs/errors.md)
- [Changelog](https://github.com/PMinderhoud/railway/blob/main/CHANGELOG.md)
- [Source](https://github.com/PMinderhoud/railway)
