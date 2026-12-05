# Concepts

## Two tracks

A `Result` travels on one of two tracks. On the **green track** it holds a value (`Ok`). As soon as a
step fails, it switches to the **red track** and holds an `Error`. Every later step sees that it is on
red and does nothing, so you check the outcome once, at the end, instead of after every call.

## The types

```csharp
public sealed record class Ok<T>(T Value);
public record class Error(string Code, string Message);

public union Result<T>(Ok<T>, Error);   // a step that produces a value
public union Result(Ok, Error);         // a step that produces none, such as an update
```

`Result<T>` and `Result` are C# 15 unions, so a `switch` over one must handle both cases, or the
compiler warns:

```csharp
string text = result switch
{
    Ok<User>(var user) => user.Name,
    Error error => error.Message,
    null => "empty",          // a default(Result<T>) holds neither
};
```

For one track, the same patterns work in an `if`. There is no `TryGetValue`: this is the same in one
line, and it can also pick out one error type:

```csharp
if (result is Ok<User>(var user))
    greeting = $"Hello {user.Name}";

if (result is NotFoundError notFound)
    logger.LogInformation("Not found: {Message}", notFound.Message);
```

For a quick check, `result.IsOk` and `result.IsError` tell the track. To get at the value, prefer a
chain method or a `switch`: a `switch` must handle both tracks, an `if` lets you forget the other one.

## Results without a value

Use the non-generic `Result` for steps that succeed or fail but return nothing, such as an update or a
delete. `Result.Success` is the success value; it allocates nothing.

```csharp
public async Task<Result> DeactivateAsync(Guid id)
{
    var user = await db.Users.FindAsync(id);
    if (user is null)
        return new NotFoundError("User", id);

    user.IsActive = false;
    await db.SaveChangesAsync();
    return Result.Success;
}
```

`WithoutValue()` turns a `Result<T>` into a `Result` when only success or failure matters.

## Making results

| You have… | Write | Track |
| --- | --- | --- |
| a value, in a method returning `Result<T>` | `return value;` | green |
| an error, in a method returning `Result<T>` or `Result` | `return new NotFoundError("User", id);` | red |
| a value, to start a chain | `value.ToResult()` | green |
| a value that may be null | `value.ToResult(new NotFoundError(...))` | green, or red when null |
| a value that may be null, and null is fine | `value.ToResult()` | green, as `Result<T?>` |
| code you do not own that throws | `Result.Try(() => ...)` / `Result.TryAsync(...)` | green, or red with the exception's error |

`ToResult()` and `ToResult(error)` also work on a lookup that returns a `Task` or a `ValueTask`, such as
EF Core's `FindAsync`: `await db.Orders.FindAsync(id).ToResult(error)`. The outcome is a
`Task<Result<T>>`, so the chain goes on as usual.

`ToResult()` on something that already is a `Result` returns it as is. Analyzer
[ROP001](analyzers/ROP001.md) warns where it would wrap an `Ok` or an `Error` instead.

## Pitfalls

### `Result<Error>`

In a `Result<Error>`, an `Error` converts as the *value* and lands on the green track. Analyzer
[ROP002](analyzers/ROP002.md) warns about it. Use a domain type as the value, or `Result` for steps
without one.

### Interfaces do not convert

C# never applies user-defined conversions from an interface type, so `return user;` does not compile
when `user` is an `IUser`. Use `return user.ToResult();` there.

### `Ok<T> x` is the wrapper, not the value

In `Ok<int> i => $"number: {i}"`, `i` is the whole `Ok<int>`, so this prints `number: Ok { Value = 5 }`.
It compiles without a warning. Unpack the value in the pattern instead: `Ok<int>(var i)` gives the
`int`, and prints `number: 5`.

### A default result is empty

`default(Result<T>)` holds neither a value nor an error. The chain methods throw an
`InvalidOperationException` on it rather than pretend it succeeded. Create results through the ways
above, never with `default`.

### Cancellation is not an error

An `OperationCanceledException` is never turned into an `Error`: not by `Result.Try`, not by any
method. Cancellation has to stop the whole chain, so it keeps propagating as an exception.

## Exceptions or errors?

Return an `Error` for problems you expect and can name: invalid input, a missing record, a rule that
says no. Keep exceptions for bugs. Where a failure *is* a bug, such as configuration at startup or a
test, `ValueOrThrow("reason")` and `ThrowIfError("reason")` turn the red track into a
`ResultException` that keeps the `Error`.

## Design decisions

- **Why the `Ok<T>` wrapper?** With `union Result<T>(T, Error)`, a `Result<Error>` or a
  `Result<object>` could not tell the tracks apart. The wrapper keeps the cases strictly separate.
  The convenience conversion from a plain value still takes an `Error` as the value when `T` is
  `object` or `Error`; analyzer [ROP002](analyzers/ROP002.md) warns about those types.
- **Why no `Where`?** A failed filter must say which error it produces, and `Where` cannot. Use
  `Ensure(predicate, error)`.
- **Why are the standard errors not sealed?** So your own errors can derive from the one that fits
  best and inherit its HTTP status. See [Errors](errors.md#your-own-errors).
