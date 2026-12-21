# Railway

Railway Oriented Programming for C# 15, built on union types. Every step returns a `Result`, and the
methods move it along one of two tracks, so you never write `if (error) return` after each call.

```csharp
using Railway;

Result<ContactSummary> summary = FindContact(id)          // Result<Contact>, NotFoundError if missing
    .Ensure(contact => contact.IsActive, new BusinessRuleError("contact.inactive"))
    .Combine(contact => FindAddress(contact.Id))
    .Map((contact, address) => new ContactSummary(contact.Name, address.City));

string text = summary.Match(
    s     => $"{s.Name} lives in {s.City}",
    error => error.Message);
```

Requires .NET 11 (C# 15).

## What's in this package

- `Result<T>` and `Result`: C# 15 unions of `Ok` and `Error`, checked for every case in a `switch`.
- The chain methods: `Map`, `Bind`, `Ensure`, `Check`, `Tap`, `TapError`, `MapError`, `Recover`, `Combine`,
  `Match`, `Switch`, `ValueOr` and more, each with an `…Async` form and on `Task<Result<T>>`.
- Standard errors such as `NotFoundError`, `ValidationError` and `BusinessRuleError`, with a stable
  code and a transient flag.
- List methods: `Sequence`, `Traverse`, `Partition`, their collect-every-error variants, and parallel
  variants with a limit for batches of calls.
- [`Optional<T>`](https://github.com/PMinderhoud/railway/blob/main/docs/optional.md) for PATCH requests:
  tells a field that was left out from one that was cleared, with JSON support that works with native AOT.
- Analyzers [ROP001](https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP001.md),
  [ROP002](https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP002.md), [ROP003](https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP003.md),
  [ROP004](https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP004.md) and
  [ROP005](https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP005.md), which catch the
  mistakes that compile but turn a failure into a success, and
  [ROP006](https://github.com/PMinderhoud/railway/blob/main/docs/analyzers/ROP006.md), which suggests
  `Ensure` for a rule written as a step.

For web apps, add [Railway.AspNetCore](https://github.com/PMinderhoud/railway/blob/main/docs/aspnetcore.md)
to return a chain straight from an endpoint.

## Documentation

- [Getting started](https://github.com/PMinderhoud/railway/blob/main/docs/getting-started.md)
- [Methods](https://github.com/PMinderhoud/railway/blob/main/docs/methods.md)
- [Errors](https://github.com/PMinderhoud/railway/blob/main/docs/errors.md)
- [Recipes](https://github.com/PMinderhoud/railway/blob/main/docs/recipes.md)
- [Changelog](https://github.com/PMinderhoud/railway/blob/main/CHANGELOG.md)
- [Source](https://github.com/PMinderhoud/railway)
