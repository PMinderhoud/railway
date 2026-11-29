# Railway

Railway Oriented Programming for C# 15, built on union types. Every step returns a `Result`, and the
methods move it along one of two tracks, so you never write `if (error) return` after each call.

```csharp
IResult response = await FindUserAsync(id)                 // Task<User?>
    .ToResult(new NotFoundError("User", id))
    .Ensure(user => user.IsActive, new BusinessRuleError("user.inactive"))
    .Combine(user => FindAddress(user.Id))
    .Map((user, address) => new ProfileDto(user, address))
    .ToHttpResult();                                       // 200 with the dto, or a ProblemDetails response
```

Requires .NET 11 (C# 15).

## Installing

The packages are published to GitHub Packages, which needs a sign-in even for public packages.
Create a GitHub personal access token with the `read:packages` scope, then add a `nuget.config`
next to your solution:

```xml
<configuration>
  <packageSources>
    <add key="github-pminderhoud" value="https://nuget.pkg.github.com/PMinderhoud/index.json" />
  </packageSources>
  <packageSourceCredentials>
    <github-pminderhoud>
      <add key="Username" value="YOUR_GITHUB_USERNAME" />
      <add key="ClearTextPassword" value="%GITHUB_PACKAGES_TOKEN%" />
    </github-pminderhoud>
  </packageSourceCredentials>
</configuration>
```

Set the `GITHUB_PACKAGES_TOKEN` environment variable to the token, and keep it out of source control. Then:

```bash
dotnet add package Railway
dotnet add package Railway.AspNetCore
```

## Releasing

Push a version tag; the Publish workflow builds, tests and pushes both packages with that version:

```bash
git tag v0.1.0
git push origin v0.1.0
```

## Packages

| Package | What it holds |
| --- | --- |
| `Railway` | `Result<T>`, `Result`, `Ok`, `Error` and the standard errors, all chain methods, the source generator for tuple overloads, analyzers ROP001 and ROP002 |
| `Railway.AspNetCore` | `ToHttpResult()` / `ToHttpCreated(…)` to end a chain as a response, `error.ToHttpProblem()`, `AddResultProblems()` for configurable status codes |

## The types

```csharp
public sealed record class Ok<T>(T Value);
public record class Error(string Code, string Message);

public union Result<T>(Ok<T>, Error);   // a step with a value
public union Result(Ok, Error);         // a step without a value; Result.Success
```

## Methods

| I want to… | Use |
| --- | --- |
| Start a chain from a plain value | `ToResult` (`ToResult(error)` turns null into an error) |
| Wrap third-party code that throws | `Result.Try` / `Result.TryAsync` (never catches cancellation) |
| Transform the value | `Map` |
| Run a step that can fail | `Bind` |
| Check a rule | `Ensure` (pass `x => new …Error(…)` to build the error from the value, only when the rule fails) |
| Log or raise an event | `Tap` (green track) / `TapError` (red track) |
| Join independent results | `Result.Combine` / `Result.CombineAll` / `Result.CombineAsync` |
| Add a value and keep the previous one | `r.Combine(x => …)` |
| Change the error | `MapError` |
| Get back from an error, such as a fallback | `Recover` (`Recover((NotFoundError e) => …)` for one error type) |
| Drop the value | `WithoutValue` |
| Get a plain value at the end | `Match`, or `ValueOr(fallback)` / `ValueOr(e => …)` |
| End with side effects only | `Switch` |
| Fail hard where an error is a bug (startup, tests) | `ValueOrThrow("reason")` / `ThrowIfError("reason")`; for your own exception `ValueOr(e => throw …)` |
| Turn a list into one result | `Sequence` / `Traverse` and their variants, see [Lists](#lists) |
| Write a long chain as steps | `from … in … select` |

A method that returns `Result<T>` can return a plain value, an `Ok<T>` or any `Error`; each lands on
the right track:

```csharp
Result<int> Parse(string text)
{
    if (!int.TryParse(text, out var number))
        return new ValidationError("number", "Not a number");   // red track
    return number;                                              // green track
}
```

Avoid `Result<Error>` (analyzer ROP002 warns): there an `Error` converts as the value, onto the green track. Conversions from
an interface type never apply (a C# rule); use `ToResult()` for those.

`Map`, `Bind`, `Tap`, `TapError`, `Ensure`, `Recover`, `Combine`, `Match` and `Switch` also exist as
`…Async`, for when the function you pass is async. Every chain method, including `MapError`,
`WithoutValue`, `ValueOr`, `ValueOrThrow` and `ThrowIfError`, also works on a `Task<Result<T>>`, so an
async chain awaits once at the end.

When a result holds a tuple of 2 to 7 values, `Map`, `Bind`, `Tap`, `Ensure`, `Match`, `Switch` and `Combine`
unpack it: `(user, address) => …`. These overloads are produced by a source generator in
`src/Railway.Generators`; never write them by hand.

### Lists

What you start with picks the row; how errors should be handled picks the column:

| You have… | Stop at the first error | Collect every error | Keep both sides |
| --- | --- | --- | --- |
| a list of results | `Sequence()` | `SequenceAll()` | `Partition()` |
| a list of values and a step that can fail | `Traverse(step)` | `TraverseAll(step)` | `Select(step).Partition()` |

`Traverse(step)` is `Select(step).Sequence()` in one call: it runs the step on each item and stops at
the first error, so later items are not processed. The `All` variants process every item; validation
errors are merged into one `ValidationError`, any other mix becomes an `AggregateError`.
`Partition` is the only one that does not return a `Result`: it gives the values and the errors
side by side, for a batch that keeps the good ones.

The outcome is one ordinary `Result<IReadOnlyList<T>>`, so the chain just continues. They do not
chain with each other: `Traverse` already did what `Sequence` would do.

```csharp
Result<OrderDto> order = FindOrder(id)
    .Bind(order => order.Lines.TraverseAll(ValidateLine))   // every invalid line, in one ValidationError
    .Map(lines => new OrderDto(id, lines));
```

`TraverseAsync` and `TraverseAllAsync` await the items one at a time, which is safe for a DbContext.

## Standard errors

| Error | Code | HTTP | Transient |
| --- | --- | --- | --- |
| `ValidationError` | `validation` | 400 | |
| `UnauthorizedError` | `unauthorized` | 401 | |
| `ForbiddenError` | `forbidden` | 403 | |
| `NotFoundError` | `not_found` | 404 | |
| `ConflictError` | `conflict` | 409 | |
| `BusinessRuleError` | `business_rule` | 422 | |
| `RateLimitedError` | `rate_limited` | 429 | yes |
| `UnavailableError` | `unavailable` | 503 | yes |
| `TimeoutError` | `timeout` | 504 | yes |
| `UnexpectedError` | `unexpected` | 500 | |
| `AggregateError` | `multiple` | 400 | when all are |

Derive your own errors from the one that fits best, so they get its status:

```csharp
public record class PaymentDeclinedError(string Reason) : BusinessRuleError("payment.declined", Reason);
```

## ASP.NET Core

```csharp
builder.Services.AddProblemDetails();
builder.Services.AddResultProblems(options =>
{
    options.Map<PaymentDeclinedError>(StatusCodes.Status402PaymentRequired);
});
```

The most specific registration wins; an error that derives directly from `Error` maps to 500 and its
message is hidden from the client.

End an endpoint's chain with `ToHttpResult()` or `ToHttpCreated(…)`; on the red track both give the
problem response from `ToHttpProblem()`:

| Method | Green track |
| --- | --- |
| `Result<T>.ToHttpResult()` | 200 OK with the value |
| `Result.ToHttpResult()` | 204 No Content |
| `Result<T>.ToHttpCreated(value => location)` | 201 Created with the value and a Location header |

```csharp
app.MapPost("/orders", (CreateOrder command, OrderService orders) =>
    orders.CreateAsync(command).ToHttpCreated(order => $"/orders/{order.Id}"));
```

For any other response, use `Match`.

## Analyzers

| Rule | Warns when |
| --- | --- |
| **ROP001** | `ToResult()` would wrap something that already is a `Result`, an `Ok` or an `Error` |
| **ROP002** | a `Result<T>` holds an `Error`, an `Ok` or another `Result` as its value, such as `Result<Error>`: an `Error` assigned to it would land on the green track |

## Building

```bash
dotnet build Railway.slnx
dotnet test Railway.slnx
```
