# Recipes

Short, complete answers to "how do I…". Each recipe uses only what the library offers today.

- [Validate input and report every invalid field](#validate-input-and-report-every-invalid-field)
- [Turn a missing record into a 404](#turn-a-missing-record-into-a-404)
- [Fall back when something is missing](#fall-back-when-something-is-missing)
- [Retry transient errors](#retry-transient-errors)
- [Wrap code that throws](#wrap-code-that-throws)
- [Map a concurrency conflict to ConflictError](#map-a-concurrency-conflict-to-conflicterror)
- [Run independent lookups in parallel](#run-independent-lookups-in-parallel)
- [Import a batch and keep the good rows](#import-a-batch-and-keep-the-good-rows)
- [Log errors without handling them](#log-errors-without-handling-them)
- [Run a step only when a condition holds](#run-a-step-only-when-a-condition-holds)
- [Apply a PATCH](#apply-a-patch)
- [Move a method from exceptions to results](#move-a-method-from-exceptions-to-results)
- [Fail fast at startup](#fail-fast-at-startup)

## Validate input and report every invalid field

Check each field on its own, then join them with `Result.CombineAll`: every error is collected and
merged into one `ValidationError`.

```csharp
public static Result<NewUser> Validate(CreateUser input) =>
    Result.CombineAll(
            Required(input.Name, "name"),
            ValidEmail(input.Email),
            InRange(input.Age, "age", 18, 120))
        .Map((name, email, age) => new NewUser(name, email, age));

private static Result<string> Required(string? value, string field) =>
    string.IsNullOrWhiteSpace(value)
        ? new Result<string>(new ValidationError(field, $"{field} is required"))
        : value.Trim();

private static Result<int> InRange(int value, string field, int min, int max) =>
    value >= min && value <= max
        ? value
        : new Result<int>(new ValidationError(field, $"{field} must be between {min} and {max}"));
```

A rule without a value, such as `Result EnsureNotBlocked(CreateUser input)`, goes after the values:
`Result.CombineAll(name, email, age, EnsureNotBlocked(input))`. Its error is collected with the others,
and the values still come out as one tuple.

Over HTTP this becomes one 400 response listing every field. For the email check, see the
[contacts sample](../samples/Railway.Samples.Contacts/Contacts.cs).

## Turn a missing record into a 404

Let the repository decide what "missing" means, with `ToResult(error)`:

```csharp
public Task<Result<Order>> FindAsync(Guid id, CancellationToken cancellationToken) =>
    db.Orders.FindAsync([id], cancellationToken)               // ValueTask<Order?>
        .ToResult(new NotFoundError("Order", id));
```

Every caller gets the same `NotFoundError`, and an endpoint that ends with `ToHttpResult()` answers 404.

## Fall back when something is missing

`Recover` with a typed parameter recovers from one error type; every other error passes through:

```csharp
Result<Settings> settings = LoadSettings(userId)
    .Recover((NotFoundError _) => Settings.Default);
```

When the fallback is itself a step that can fail, return its result:

```csharp
Task<Result<Product>> product = cache.FindAsync(id)
    .RecoverAsync((NotFoundError _) => database.FindAsync(id));
```

For a plain value at the end instead of a result, use `ValueOr(Settings.Default)`.

## Retry transient errors

`Result.RetryAsync` retries only while `IsTransient` is true, and honours `RetryAfter` when the error
has one:

```csharp
var rates = await Result.RetryAsync(
    ct => exchangeRates.GetAsync("EUR", ct),
    new RetryOptions { MaxAttempts = 4 },
    cancellationToken);
```

`NotFoundError`, `ValidationError` and the other final errors return at once: retrying cannot change
them. See [Retrying](methods.md#retrying) for the options.

## Wrap code that throws

Put `Result.Try` around code you do not own, and say which exceptions mean what:

```csharp
Task<Result<Invoice>> invoice = Result.TryAsync(
    () => billingClient.GetInvoiceAsync(id),
    ex => ex switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => new NotFoundError("Invoice", id),
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => new RateLimitedError(),
        TimeoutException => new TimeoutError(),
        _ => new UnexpectedError(ex),
    });
```

Cancellation is never caught, so a cancelled request still stops the chain.

## Map a concurrency conflict to ConflictError

```csharp
public Task<Result> SaveAsync(CancellationToken cancellationToken) =>
    Result.TryAsync(
            () => db.SaveChangesAsync(cancellationToken),
            ex => ex is DbUpdateConcurrencyException
                ? new ConflictError("Someone else changed this record; reload and try again")
                : new UnexpectedError(ex))
        .WithoutValue();
```

`SaveChangesAsync` returns the number of rows, so `TryAsync` gives a `Result<int>`; `WithoutValue()`
keeps only success or failure.

## Run independent lookups in parallel

`Result.CombineAsync` starts every lookup at once and joins the results; the first error wins:

```csharp
var dashboard = await Result.CombineAsync(
        users.FindAsync(userId),
        orders.RecentAsync(userId),
        notifications.UnreadAsync(userId))
    .Map((user, recent, unread) => new Dashboard(user, recent, unread));
```

Do not use it with one `DbContext` for all three: a `DbContext` does not allow parallel queries. Chain
`BindAsync` or `CombineAsync(x => …)` instead, which run one after another.

## Import a batch and keep the good rows

`Partition` splits the outcome into values and errors, so one bad row does not stop the rest:

```csharp
var (imported, failed) = rows.Select(ImportRow).Partition();

foreach (var error in failed)
    logger.LogWarning("Row skipped: {Code} {Message}", error.Code, error.Message);
```

## Log errors without handling them

`TapError` runs on the red track and passes the error on unchanged:

```csharp
return await orders.CreateAsync(command)
    .TapError(error => logger.LogWarning("Order not created: {Code}", error.Code))
    .ToHttpCreated(order => $"/orders/{order.Id}");
```

## Run a step only when a condition holds

There are no `…If` variants such as `TapIf` or `BindIf`: put the condition in the lambda. A value and
an error both convert to a result, so the step and the way past it fit in one `?:`:

| Only when the condition holds… | Write |
| --- | --- |
| do something on the side | `.Tap(order => { if (order.IsNew) mailer.Welcome(order); })` |
| run a step that can fail, and keep the value | `.Check(order => order.IsNew ? inventory.Reserve(order) : Result.Success)` |
| run a step that changes the value | `.Bind(order => order.IsDraft ? Publish(order) : order)` |
| change the value with a step that cannot fail | `.Map(order => order.IsDraft ? order with { Status = OrderStatus.Open } : order)` |
| run an async step | `.CheckAsync(order => order.IsNew ? inventory.ReserveAsync(order) : Task.FromResult(Result.Success))` |

The condition is checked for each value when it arrives, so it can read the value itself. To *fail*
when a condition does not hold, use `Ensure` instead.

To start from a condition, write the same `?:` where the result is expected:

```csharp
Result<int> age = input >= 18 ? input : new ValidationError("age", "You must be 18 or older");
Result open = order.IsOpen ? Result.Success : new BusinessRuleError("order.closed");
```

A value of an interface type does not convert by itself, a C# rule: write `order.ToResult()` for the
branch that keeps it.

## Apply a PATCH

Take an [`Optional`](optional.md) per field: left out keeps the value, `null` clears it. Keep each
field that was left out, then check the whole result with the same rules as a new one:

```csharp
public sealed record ContactPatch(Optional<string?> FirstName, Optional<string?> LastName, Optional<string?> Email);

public Task<Result<ContactSummary>> UpdateAsync(Guid id, ContactPatch patch, CancellationToken cancellationToken) =>
    contacts.FindAsync(id, cancellationToken)
        .Map(current => current with
        {
            FirstName = patch.FirstName.ValueOr(current.FirstName),
            LastName = patch.LastName.ValueOr(current.LastName),
            Email = patch.Email.ValueOr(current.Email),
        })
        .Bind(ContactValidator.Validate)
        .CheckAsync(valid => contacts.UpdateAsync(new Contact(valid.Id, valid.FirstName, valid.LastName, valid.Email), cancellationToken))
        .Map(valid => new ContactSummary(valid.Id, valid.FullName, valid.Email));
```

```csharp
app.MapPatch("/contacts/{id:guid}", (Guid id, ContactPatch patch, ContactService service, CancellationToken ct) =>
    service.UpdateAsync(id, patch, ct).ToHttpResult());
```

Reading the body needs no setup. A cleared first name then fails like a missing one, with one 400
listing every invalid field. Where a field may be left out but never cleared, refuse `null` up front
with `patch.FirstName.NotNull(error)`.
The [contacts sample](../samples/Railway.Samples.Contacts/Contacts.cs) has this endpoint.

## Move a method from exceptions to results

Before: callers have to know which exceptions to catch.

```csharp
public Order Cancel(Guid id)
{
    var order = db.Orders.Find(id) ?? throw new KeyNotFoundException($"Order {id}");
    if (order.IsShipped)
        throw new InvalidOperationException("Order has already shipped");
    order.Cancel();
    return order;
}
```

After: the signature says it can fail, and each failure has a type.

```csharp
public Result<Order> Cancel(Guid id) =>
    db.Orders.Find(id)
        .ToResult(new NotFoundError("Order", id))
        .Ensure(order => !order.IsShipped, new BusinessRuleError("order.already_shipped", "Order has already shipped"))
        .Tap(order => order.Cancel());
```

Keep exceptions for bugs. Where a caller cannot handle a failure, it can still leave the railway with
`ValueOrThrow("reason")`.

## Fail fast at startup

Configuration that must be valid for the app to run is the place where a failure is a bug:

```csharp
var settings = AppSettings.Load(builder.Configuration)       // Result<AppSettings>
    .ValueOrThrow("The app cannot start without valid settings");
```

The `ResultException` keeps the `Error`, so the startup log shows exactly what was wrong.
