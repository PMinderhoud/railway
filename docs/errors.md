# Errors

An `Error` is an expected failure: it has a stable `Code` for logs and API clients, and a `Message`
for the user. Match on the error's *type* in your code, not on its code.

## Standard errors

| Error | Code | HTTP | Transient | Extra properties |
| --- | --- | --- | --- | --- |
| `ValidationError` | `validation` | 400 | | `Fields` (field name → messages) |
| `UnauthorizedError` | `unauthorized` | 401 | | |
| `ForbiddenError` | `forbidden` | 403 | | |
| `NotFoundError` | `not_found` | 404 | | `Resource`, `Id` (pass an `int`, `long`, `Guid` or `string`) |
| `ConflictError` | `conflict` | 409 | | |
| `BusinessRuleError` | `business_rule` | 422 | | `Rule` |
| `RateLimitedError` | `rate_limited` | 429 | yes | `RetryAfter` |
| `UnavailableError` | `unavailable` | 503 | yes | `RetryAfter` |
| `TimeoutError` | `timeout` | 504 | yes | |
| `UnexpectedError` | `unexpected` | 500 | | `Exception`, for logging only |
| `AggregateError` | `multiple` | 400 | when all are | `Errors` |

Each sets its code and a default message; pass a message to override it:
`new ForbiddenError("Only admins can export")`.

## When to use which

- **`NotFoundError`**: the thing asked for does not exist, such as an order id that is not in the
  database. You can also use it instead of `ForbiddenError` when you do not want to reveal that
  something exists.
- **`ValidationError`**: the input itself is wrong, which you can see from the request alone, without
  looking at any data: an email without `@`, an empty required field.
- **`BusinessRuleError`**: the input is valid, but the current state of the system forbids the action,
  such as cancelling an order that has already shipped. Retrying does not help until the situation
  changes. Give `Rule` a fixed name such as `order.already_shipped`, so clients can react without
  parsing the message.
- **`ConflictError`**: two changes collide, such as someone else saving the same record first.
  Retrying with fresh data may succeed.
- **`UnauthorizedError`**: the user is not signed in, or the sign-in expired.
- **`ForbiddenError`**: the user is signed in but not allowed to do this.
- **`TimeoutError`**, **`UnavailableError`**, **`RateLimitedError`**: temporary trouble that may pass;
  see [Transient errors](#transient-errors).
- **`UnexpectedError`**: something broke that nobody planned for. Use it at the boundary when you catch
  an exception, never for problems you can name.

## Your own errors

Derive from the standard error that fits best. Your error then gets that error's HTTP status, and
code that handles the standard error handles yours too:

```csharp
public record class PaymentDeclinedError(string Reason)
    : BusinessRuleError("payment.declined", Reason);
```

`PaymentDeclinedError` returns a 422 with `rule: "payment.declined"`. Its `Code` stays
`business_rule`; `Rule` tells the two apart. To give it a status of its own, register it in
[ASP.NET Core](aspnetcore.md#status-codes).

Derive from `Error` directly only when no standard error fits. Such an error maps to 500 unless you
register it.

## Transient errors

`error.IsTransient` is true for `TimeoutError`, `UnavailableError` and `RateLimitedError`, and for an
`AggregateError` whose errors all are. Retry only those; every other error is final. Over HTTP,
`RetryAfter` becomes a `Retry-After` header.

## AggregateError

`CombineAll`, `SequenceAll` and `TraverseAll` collect every error. If all of them are
`ValidationError`s they are merged into one `ValidationError` with every field. Any other mix becomes
an `AggregateError`, whose `Errors` lists them. Its HTTP response lists each error with its code, its
message and its details, such as the fields of a `ValidationError`, and [Railway.Http](http.md) reads
each back into its own type.
If one of them is a server failure, such as an `UnexpectedError`, the response is a 500 that hides
them all, like any unexpected error, and each failure is logged.

## Exceptions

- **Expected problems are errors, not exceptions.** Throwing for a missing record makes the caller
  guess what can go wrong.
- **Wrap code that throws at the boundary** with `Result.Try(() => …, ex => error)`. Without the second
  argument the exception becomes an `UnexpectedError`, which keeps it for logging and never shows it
  to users.
- **Cancellation stays an exception.** No method turns an `OperationCanceledException` into an
  `Error`, so a cancelled request stops the whole chain.
- **Where a failure is a bug**, `ValueOrThrow("reason")` and `ThrowIfError("reason")` throw a
  `ResultException` whose `Error` property holds the error.
