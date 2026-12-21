# Methods

Every method below runs only on the track it is for and passes the other track through unchanged.

| I want to… | Use |
| --- | --- |
| Transform the value | [`Map`](#map-and-bind) |
| Run a step that can fail | [`Bind`](#map-and-bind) |
| Check a rule | [`Ensure`](#ensure) |
| Run a step that can fail, and keep the value | [`Check`](#check) |
| Log or raise an event | [`Tap` / `TapError`](#tap-and-taperror) |
| Change the error | [`MapError`](#maperror-and-recover) |
| Get back from an error, such as a fallback | [`Recover`](#maperror-and-recover) |
| Join independent results | [`Result.Combine` / `CombineAll` / `CombineAsync` / `CombineAllAsync`](#combine) |
| Add a value and keep the previous one | [`r.Combine(x => …)`](#combine) |
| Drop the value | `WithoutValue()` |
| Get a plain value at the end | [`Match`, `ValueOr`](#leaving-the-railway) |
| End with side effects only | [`Switch`](#leaving-the-railway) |
| Fail hard where an error is a bug | [`ValueOrThrow` / `ThrowIfError`](#leaving-the-railway) |
| Turn a list into one result | [`Sequence` / `Traverse`](lists.md) |
| Write a long chain as steps | [`from … in … select`](#query-syntax) |
| Retry a step while it fails with a transient error | [`Result.RetryAsync`](#retrying) |
| Give a step a time limit | [`Result.TimeoutAsync`](#time-limits) |
| End an endpoint | [`ToHttpResult` / `ToHttpCreated`](aspnetcore.md) |

## Map and Bind

The one choice you make at every step: **can the step fail?** If it can, it returns a `Result` and you
use `Bind`. If it cannot, use `Map`.

```csharp
Result<string> email = FindUser(id)        // Result<User>
    .Map(user => user.Email)               // cannot fail
    .Bind(ValidateEmail);                  // can fail: returns Result<string>
```

`Bind` also connects to a step without a value (`Func<T, Result>`), and back (`Result.Bind(() => …)`).

## Ensure

Checks a rule and switches to the red track when it does not hold. The first argument is the rule the
value must meet; the second is the error for when it does not. The error comes in two forms:

```csharp
// An error. Written as new BusinessRuleError(...) here, it would be built on every call, also when the
// rule holds; an error that already exists, such as this field, is ready to pass.
static readonly Error UserInactive = new BusinessRuleError("user.inactive");
.Ensure(user => user.IsActive, UserInactive)

// A function that builds the error: called only when the rule fails, and it gets the value.
.Ensure(order => !order.IsShipped, order => new BusinessRuleError("order.shipped", $"Order {order.Id} has already shipped"))
```

| Use | When |
| --- | --- |
| the error itself | it already exists, such as a `static readonly` field, so there is nothing to build |
| a function | the message uses the value, or building the error costs something; this is also the safe default |

Both forms behave the same on the track; the difference is only when, and how often, the error is built.

A `Check` or `Bind` whose lambda only returns an error or the value it was given is a rule written the
long way round, such as `.Check(user => user.IsActive ? Result.Success : new BusinessRuleError("user.inactive"))`.
[ROP006](analyzers/ROP006.md) suggests `Ensure`, and its quick fix rewrites it. The fix uses a function
for a new error, so the error is still built only when the rule fails, as in the original, and passes an
existing error as it is.

## Check

Runs a step that can fail and **keeps the current value**: the chain continues with the same value, or
switches to the red track with the step's error.

```csharp
await FindOrderAsync(id)
    .CheckAsync(order => inventory.ReserveAsync(order))         // returns a Result
    .CheckAsync(order => mailer.SendConfirmationAsync(order))   // returns a Result<MessageId>; the id is ignored
    .Map(order => new OrderDto(order));                         // still the order
```

| | The step returns | The value afterwards |
| --- | --- | --- |
| `Ensure` | a `bool` rule, with your error | the same |
| `Check` | a `Result` or `Result<U>`, with its own error | the same |
| `Bind` | a `Result<U>` | the step's value |
| `Tap` | nothing; it cannot fail | the same |

## Tap and TapError

Side effects without changing anything: `Tap` on the green track, `TapError` on the red.

```csharp
.Tap(order => logger.LogInformation("Created order {Id}", order.Id))
.TapError(error => logger.LogWarning("Order failed: {Code}", error.Code))
.TapError((UnexpectedError e) => logger.LogError(e.Exception, "Order broke"))   // only this error type
```

## MapError and Recover

`MapError` changes the error and stays on the red track. `Recover` returns a new result, usually
getting back onto the green track:

```csharp
.MapError(error => new UnavailableError(message: error.Message))
.MapError((TimeoutError _) => new UnavailableError())   // only for this error type; others pass through

.Recover((NotFoundError _) => DefaultSettings)          // only for this error type; others pass through
.Recover(error => cache.TryGet(id, out var hit) ? hit : error)
```

A typed lambda parameter, such as `(NotFoundError _) => …`, acts on that error type and its subclasses
only. It works the same for `MapError`, `Recover`, `TapError` and their `Async` forms. Write the type on
the parameter, not as `MapError<NotFoundError>(…)`: explicit type arguments would also need the
value type, a C# rule for extension methods.

## Combine

| You need… | Use | Errors | Runs |
| --- | --- | --- | --- |
| several independent results together | `Result.Combine(r1, r2, …)` | first wins | already done |
| the same, for validation | `Result.CombineAll(r1, r2, …)` | all collected | already done |
| the same, with rules that have no value | `Result.CombineAll(r1, r2, …, rule1, rule2, …)` | all collected | already done |
| the same, for async steps | `Result.CombineAsync(t1, t2, …)` | first wins | in parallel |
| the same, for async validation | `Result.CombineAllAsync(t1, t2, …)` | all collected | in parallel |
| a value based on the current one, keeping both | `r.Combine(x => …)` | first wins | one after another |

```csharp
var profile = FindUser(id)
    .Combine(user => FindAddress(user.Id))
    .Map((user, address) => new Profile(user, address));
```

Up to 7 values stay in one flat tuple, and `Map`, `Bind`, `Tap`, `Ensure`, `Check`, `Match`, `Switch`
and `Combine` unpack it into separate parameters. Past 7, map into a named record.

## Leaving the railway

Leave once, at the edge of the application: an endpoint, a UI component, a message handler.

| Method | Gives |
| --- | --- |
| `Match(value => …, error => …)` | a plain value from either track |
| `Switch(value => …, error => …)` | nothing; runs one action per track |
| `ValueOr(fallback)` / `ValueOr(error => …)` | the value, or a fallback |
| `ValueOrDefault()` | the value, or `null` (`0` for an `int`); `ValueOr(null)` does not compile |
| `ValueOrThrow("reason")` | the value, or a `ResultException` that keeps the `Error` |
| `ThrowIfError("reason")` | nothing, or a `ResultException`; for a `Result` without a value |

Use the throwing forms only where a failure is a bug, such as startup code or a test. For your own
exception type, write `ValueOr(error => throw new MyException(error.Message))`.

## Query syntax

`Select` and `SelectMany` let you write a chain of `Bind`s as steps, with earlier values still in
scope:

```csharp
var summary =
    from user     in FindUser(id)
    from order    in FindOrder(user.LastOrderId)
    from discount in CalculateDiscount(user, order)
    select new Summary(user, order, discount);
```

Each `from` is a `Bind`, so the steps run one after another and the first error wins.

## Async

Two rules cover every async chain:

- **The `Async` suffix means the function you pass is async**: `MapAsync`, `BindAsync`, `TapAsync`,
  `TapErrorAsync`, `EnsureAsync`, `CheckAsync`, `RecoverAsync`, `CombineAsync`, `MatchAsync`, `SwitchAsync`.
- **Every method also works on a `Task<Result<T>>`**, so you chain on and await once at the end.

```csharp
string text = await FindUserAsync(id)              // Task<Result<User>>
    .BindAsync(user => FindAddressAsync(user.Id))  // async step
    .Map(address => address.PostalCode)            // sync step on an async chain
    .Match(code => code, error => error.Message);
```

`Result.CombineAsync` runs its steps in parallel with `Task.WhenAll`, so all of them run even if one
fails. A chain of `BindAsync` stops at the first error and does not start the later steps.

### ValueTask

Some APIs return a `ValueTask`, such as EF Core's `FindAsync` and many caches. Railway accepts them
where a chain meets them, and the chain itself stays on `Task`:

| You have | Use |
| --- | --- |
| a `ValueTask<T?>` lookup | `ToResult(error)` turns null into that error; `ToResult()` keeps null as a value |
| a `ValueTask<Result<T>>` or `ValueTask<Result>` | `ToResult()`, to go on chaining |
| a step that returns a `ValueTask<Result…>` | `BindAsync(step)` or `CheckAsync(step)` |

```csharp
var order = await db.Orders.FindAsync(id)          // ValueTask<Order?>
    .ToResult(new NotFoundError("Order", id))      // Task<Result<Order>>
    .CheckAsync(order => cache.StoreAsync(order))  // a step that returns a ValueTask<Result>
    .Map(order => new OrderDto(order));
```

An `async` lambda picks the `Task` form, so `BindAsync(async x => …)` works as before. To use the
`ValueTask` form with an `async` lambda, give its return type: `async ValueTask<Result<U>> (x) => …`.

## Retrying

`Result.RetryAsync` runs a step again while it fails with a transient error (`IsTransient`):
`TimeoutError`, `UnavailableError`, `RateLimitedError`, or your own error that overrides it. Every
other error returns at once, because retrying cannot change it.

```csharp
Result<Invoice> invoice = await Result.RetryAsync(
    ct => billing.FetchInvoiceAsync(id, ct),
    new RetryOptions { MaxAttempts = 5, OnRetry = (e, attempt, wait) => log.Retrying(e.Code, attempt, wait) },
    cancellationToken);
```

| Option | Default |
| --- | --- |
| `MaxAttempts` | 3, the first run included |
| `BaseDelay` | 200 ms, doubling every retry, with jitter (`Jitter`) |
| `MaxDelay` | 30 seconds; an error whose `RetryAfter` asks for longer is returned at once |
| `ShouldRetry` | `e => e.IsTransient` |
| `OnRetry` | none; called before each wait, such as for logging |
| `TimeProvider` | `TimeProvider.System`; replace it in tests |

- **`RetryAfter`** on an `UnavailableError` or `RateLimitedError` is used instead of the backoff.
- **The cancellation token** goes to the step and to the waits, and cancellation is never caught.
  Neither are exceptions from the step: wrap code that throws in `Result.TryAsync` inside the step.
- **It takes a function, not a result**: a `Result` is the outcome of a run that already happened, so
  only the step itself can be run again. Inside a chain, retry one step with
  `.BindAsync(order => Result.RetryAsync(ct => payments.ChargeAsync(order, ct)))`.
- **The 30-second cap suits a request**, where nobody waits longer. For background work, such as a
  queue consumer, allow more: `new RetryOptions { MaxAttempts = 5, MaxDelay = TimeSpan.FromMinutes(2) }`.

## Time limits

`Result.TimeoutAsync` gives a step a time limit and turns an overrun into a `TimeoutError`. That error
is transient, so inside `RetryAsync` every attempt gets its own limit:

```csharp
var rates = await Result.RetryAsync(
    ct => Result.TimeoutAsync(t => exchangeRates.GetAsync("EUR", t), TimeSpan.FromSeconds(2), ct),
    cancellationToken: cancellationToken);
```

- **The step gets a token** that combines the limit and your own token. Pass it on to the database,
  HttpClient and so on: a step that ignores it runs to its end.
- **Only the limit becomes an error.** When your own token is cancelled, the
  `OperationCanceledException` keeps propagating, as everywhere in Railway.
- **`timeProvider`** replaces the clock in tests.
