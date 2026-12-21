# Changelog

All notable changes to the Railway packages are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/). Until 1.0.0, a minor version may contain breaking changes;
they are always listed under **Changed** or **Removed**, marked **Breaking**.

## [Unreleased]

## [0.9.0] - 2026-12-21

### Fixed

- An `AggregateError` no longer loses the details of its errors over HTTP. The response lists each error
  with its details (`fields`, `rule`, `resource`, `id`, `idType`, `retryAfter`, and nested `errors`), and
  `Railway.Http` reads each back into its own type. A form whose fields and a rule both fail now shows each
  field message under its field in `RailwayValidator`, instead of one message in the summary.

### Added

- Analyzer ROP006, with a quick fix: a lambda in `Check`, `CheckAsync`, `Bind` or `BindAsync` that
  only returns an error or the value it was given is a rule, and the IDE suggests `Ensure` or
  `EnsureAsync`. Its severity is Info, so it does not show in the build.
- Quick fixes in the IDE for two analyzers: ROP003 writes `_ = ` before an ignored result, and ROP005
  adds the missing `[JsonSerializable(typeof(X))]` to the JSON context. They come in the `Railway`
  package, in a new `Railway.CodeFixes.dll` next to the analyzers.
- A 404 response carries the `resource`, `id` and `idType` of the `NotFoundError`, and `Railway.Http` reads
  them back. `idType` is `int`, `long`, `guid` or `string`; the id comes back in that type, and as a string
  when it does not fit.

### Changed

- `ResultProblemOptions.Default` is internal. It was public and could be changed, which changed the
  mappings for every app in the process. Use `AddResultProblems(options => options.Map<…>(…))`.

## [0.8.0] - 2026-12-12

### Added

- A new package, `Railway.AspNetCore.Components`, with `RailwayValidator` for Blazor forms. Put it in an
  `EditForm` next to `DataAnnotationsValidator` and call `Show(error)`: each field of a `ValidationError`
  appears under its input, any other error in the `ValidationSummary`. A field's message goes away when the
  field changes, all of them on the next submit. It uses no reflection, so it adds no
  trim or AOT warnings of its own.

## [0.7.0] - 2026-12-07

### Added

- Async checks on `Optional<T>`, next to their sync forms: `ValidateAsync(value => Task<Result>)` for a rule
  without a value, such as "this email is not taken yet", `EnsureAsync(predicate, error)`, and
  `ValidateAsync(validate, nullError)`, which refuses a provided `null` first.

### Changed

- Analyzer ROP002 also warns about a `Result<T>` whose `T` an `Error` converts to, such as
  `Result<object>`, `Result<dynamic>` or `Result<IEquatable<Error>>`: assigning an error to one gave a
  success that held the error.
- `Result<T>` and `Result` are `readonly` unions, so reading one from a `readonly` field or an `in` parameter
  no longer makes a defensive copy.
- The library's own code uses the C# 15 union idioms: it switches on a result itself rather than on its
  `Value`, and returns an `Ok` or an `Error` without wrapping it in a `Result`. No behaviour changes.

### Fixed

- An `Optional<X>` of a private or protected nested type no longer breaks the build: the generated JSON
  registration could not see the type (CS0122). Such a type is now skipped; register it yourself with
  `OptionalJsonConverters.Register<X>()`.
- A problem response for an `AggregateError` that holds a server failure, such as an `UnexpectedError`, is a
  500 that hides the messages, and each failure is logged. It was a 400 that listed the internal message and
  logged nothing.
- A `Retry-After` of more than 68 years no longer overflows into a negative header.
- `RetryAsync` with a `BaseDelay` of zero no longer throws after 1,024 attempts.

## [0.6.0] - 2026-12-05

### Added

- `Optional<T>`: whether a value was provided, mainly for PATCH requests. `Unset` keeps the current value,
  `Set(null)` clears it and `Set(value)` uses it. A union struct, so `default` is `Unset`, a `switch` needs
  only a `Set<T>` and an `Unset` case, and `Optional<string?> x = null;` is `Set(null)`.
- Methods on `Optional<T>`: `IsSet`, `IsUnset`, `TryGetValue(out var value)`, `ValueOr`, `ValueOrDefault`, `Match`, `Tap` and
  `Map`, and a bridge to `Result`: `Validate`, `ValidateAsync` and `Ensure` check only a provided value,
  `ToResult(errorIfUnset)` makes a field required, and `NotNull(error)` refuses a provided `null`, also
  combined as `Validate(validate, nullError)`.
- JSON for `Optional<T>`, also with native AOT: a missing property stays `Unset` and `null` becomes
  `Set(null)`. The Railway source generator registers the converter for every `Optional<X>` in your code;
  `OptionalJsonConverters.Register<T>()` covers one it cannot see. `WithOptionalSupport()` on JSON options
  leaves `Unset` properties out when writing, and writing an `Unset` without it throws instead of sending
  `null`. A source-generated `JsonSerializerContext` must list each value type itself.
- `AddOptionalJson()` in `Railway.AspNetCore`: applies `WithOptionalSupport()` to minimal APIs and MVC.
  `Railway.Http` reads `Optional` responses without setup.
- The `Railway.AspNetCore.OpenApi` package: `AddOptionalSupport()` on `OpenApiOptions` describes an
  `Optional<T>` property exactly like a plain `T` property, and not as required.
- Analyzer ROP004: warns when a type with an `Optional` is written as JSON without `WithOptionalSupport()`,
  without options or through a source-generated context directly, where an `Unset` property would throw.
- Analyzer ROP002 also warns about `Optional<Optional<T>>`, `Optional<Set<T>>` and `Optional<Unset>`.
- Analyzer ROP005: warns when a source-generated `JsonSerializerContext` reaches an `Optional<X>` but never
  generates the metadata for `X`, which would fail at runtime.
- Documentation for `Optional<T>` in `docs/optional.md`, a PATCH recipe, and `PATCH /contacts/{id}` in the
  contacts sample, which its client sample calls.
- IntelliSense for the standard errors: what each constructor parameter means and the default message, and
  `Resource`, `Id`, `RetryAfter`, `Exception`, `Errors` and `IsTransient`. Also for `ErrorResult` and the
  `ResultProblemOptions` constructor.

## [0.5.0] - 2026-12-03

### Added

- `ValueOrDefault()`: the value, or `null` for a class (`0` for an `int`). `ValueOr(null)` does not compile,
  because `null` also fits the overload that takes a function.
- `Result.CombineAll(r1, …, rule1, …)`: rules without a value, such as "the customer is not blocked",
  join the values and their errors are collected with the rest. `Result.CombineAll(rule1, rule2, …)`
  checks rules only.

## [0.4.0] - 2026-12-03

### Added

- `ProducesError<TError>()` on an endpoint or a group: OpenAPI sees only the named errors, with their
  status from `ResultProblemOptions`, and 500. Works on typed and untyped results.

### Fixed

- `Railway.Http`: a connection that drops while the body is read, with `ResponseHeadersRead`, threw an
  `HttpIOException`. It is now an `UnavailableError`, and an error response whose body is lost keeps its
  status.

## [0.3.0] - 2026-12-02

### Added

- A README per package for NuGet, with absolute links, and this changelog as the packages' release notes.
- Help links on analyzers ROP001 and ROP002 that open their documentation from the IDE.
- Documentation in `docs/`, including recipes for common tasks, and a contacts sample that CI builds.
- IntelliSense for every chain method: parameters, return values and type parameters, with examples
  for `Map`, `Bind`, `Ensure`, `Match`, `Combine` and `Recover`.
- `Result.RetryAsync` with `RetryOptions`: runs a step again while it fails with a transient error,
  with backoff, jitter, the error's own `RetryAfter`, and cancellation.
- `Result.TimeoutAsync`: gives a step a time limit and turns an overrun into a `TimeoutError`, so with
  `RetryAsync` every attempt gets its own limit. The caller's own cancellation still propagates.
- `Check` / `CheckAsync`: runs a step that can fail, such as a save or a reservation, and keeps the
  current value. Where `Ensure` checks a `bool` rule, `Check` runs a step that returns a `Result`.
- Analyzer ROP003: warns when a `Result`, or a task of one, is returned and then ignored, so its error
  would go unnoticed. `_ = …` marks a result that is ignored on purpose.
- `TraverseParallelAsync`, `TraverseAllParallelAsync` and `PartitionParallelAsync`: run up to a limit of
  items at the same time, with the values in item order. `TraverseParallelAsync` stops at the first
  error and cancels the running items.
- `PartitionAsync`: a batch with an async step that keeps the good ones.
- `ToHttpAccepted()`: 202 Accepted with the value, optionally with a Location header such as a status
  endpoint.
- `ToTypedHttpResult()`, `ToTypedHttpCreated(…)`, `ToTypedHttpAccepted(…)` and
  `ToTypedHttpResult(value => TypedResults.…)`: the same responses as their untyped forms, typed, so
  OpenAPI sees the success response and every problem status from `ResultProblemOptions`. A file or a
  redirect carries no OpenAPI metadata and still needs `.Produces(…)`.
- `ValueTask` where a chain meets it: `ToResult(error)` and `ToResult()` on a `ValueTask<T?>` lookup
  such as EF Core's `FindAsync`, `ToResult()` on a `ValueTask<Result…>`, and `BindAsync` / `CheckAsync`
  with a step that returns a `ValueTask<Result…>`. An `async` lambda still picks the `Task` form, so
  existing code compiles unchanged.
- `ToResult()` on a `Task<T>`, which keeps null as a value, next to the existing `ToResult(error)`.
- Typed `MapError`, `TapError` and `TapErrorAsync`: `MapError((TimeoutError e) => …)` acts on that
  error type only, the same way `Recover` already did.
- `ToHttpResult(value => …)` and `ToHttpResult(() => …)`: your own success response, such as a file,
  a redirect or 202 Accepted, with the standard problem response on an error.
- The `Railway.Http` package: `ToResultAsync()` on an `HttpClient` response gives the value, or the
  matching error read from the status, the ProblemDetails body and `Retry-After`. A failed connection
  becomes an `UnavailableError` and an HttpClient timeout a `TimeoutError`, so `RetryAsync` retries
  them. It is the inverse of `ToHttpProblem()`, and AOT-safe with a `JsonTypeInfo<T>`.
- All packages are marked AOT compatible; the problem response no longer needs reflection-based JSON
  when `AddProblemDetails()` was not called.

### Fixed

- The problem response for an `AggregateError` failed with native AOT: its `errors` list was built
  from anonymous types, which source-generated JSON cannot serialize. It is now a `JsonElement`; the
  JSON clients receive is unchanged.

## [0.2.0] - 2026-11-29

### Added

- `IsOk` and `IsError` extension properties on `Result<T>` and `Result`.
- `Ensure` with an error built from the value, only when the rule fails.
- `TapError` / `TapErrorAsync` for side effects on the red track.
- `Recover` / `RecoverAsync` to get back to the green track, optionally for one error type:
  `Recover((NotFoundError e) => …)`.
- `Switch` / `SwitchAsync` to leave the railway with one action per track.
- `ValueOr(fallback)` and `ValueOr(error => …)`.
- `ValueOrThrow(reason)` and `ThrowIfError(reason)`, which throw a `ResultException` that keeps the `Error`.
- `TraverseAll` and `TraverseAllAsync`, which process every item and collect every error.
- Railway.AspNetCore: `ToHttpResult()` (200 or 204) and `ToHttpCreated(value => location)` (201),
  on results and on `Task<Result…>`.

### Changed

- **Breaking**: `error.ToProblem()` is now `error.ToHttpProblem()`, so every response method reads `ToHttp…`.
- All extension methods use C# 14 extension blocks. Call sites are unchanged.
- The generator and analyzers build against Roslyn 5.0.

## [0.1.0] - 2026-11-29

### Added

- `Result<T>` and `Result` as C# 15 unions of `Ok<T>` / `Ok` and `Error`, with `Result.Success`.
- Implicit conversions: a method returning `Result<T>` can return a plain value, an `Ok<T>` or any `Error`.
- `ToResult()`, `ToResult(error)` for null values and awaited lookups, and `Result.Try` /
  `Result.TryAsync` for code that throws. Cancellation is never turned into an error.
- Chain methods `Map`, `Bind`, `Ensure`, `Tap`, `MapError`, `Combine`, `WithoutValue` and `Match`,
  with `…Async` forms and overloads on `Task<Result<T>>`.
- Tuple overloads for 2 to 7 values, produced by a source generator.
- `Result.Combine`, `Result.CombineAll`, `Result.CombineAsync` and `Result.CombineAllAsync`.
- List methods `Sequence`, `SequenceAll`, `Traverse`, `TraverseAsync` and `Partition`.
- Query syntax through `Select` and `SelectMany`.
- Standard errors: `ValidationError`, `UnauthorizedError`, `ForbiddenError`, `NotFoundError`,
  `ConflictError`, `BusinessRuleError`, `RateLimitedError`, `UnavailableError`, `TimeoutError`,
  `UnexpectedError` and `AggregateError`, with `IsTransient`.
- Analyzers ROP001 (`ToResult()` on a value that already is a result) and ROP002 (`Result<Error>` and similar).
- Railway.AspNetCore: `error.ToProblem()` and `AddResultProblems()` with configurable status codes.
- Publishing to GitHub Packages on version tags.

[Unreleased]: https://github.com/PMinderhoud/railway/compare/v0.9.0...HEAD
[0.9.0]: https://github.com/PMinderhoud/railway/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/PMinderhoud/railway/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/PMinderhoud/railway/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/PMinderhoud/railway/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/PMinderhoud/railway/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/PMinderhoud/railway/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/PMinderhoud/railway/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/PMinderhoud/railway/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/PMinderhoud/railway/releases/tag/v0.1.0
