# Changelog

All notable changes to the Railway packages are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/). Until 1.0.0, a minor version may contain breaking changes;
they are always listed under **Changed** or **Removed**, marked **Breaking**.

## [Unreleased]

The first release, 0.1.0, is not published yet. It will contain everything below.

### Added

- `Result<T>` and `Result` as C# 15 unions of `Ok<T>` / `Ok` and `Error`, with `Result.Success`,
  `IsOk` and `IsError`.
- Implicit conversions: a method returning `Result<T>` can return a plain value, an `Ok<T>` or any
  `Error`.
- `ToResult()`, `ToResult(error)` for null values and awaited lookups, and `Result.Try` /
  `Result.TryAsync` for code that throws. Cancellation is never turned into an error.
- Chain methods `Map`, `Bind`, `Ensure` (with a fixed error or one built from the value), `Tap`,
  `TapError`, `MapError`, `Recover` (optionally for one error type), `Combine`, `WithoutValue`,
  `Match`, `Switch`, `ValueOr`, `ValueOrThrow` and `ThrowIfError`, with `…Async` forms and overloads
  on `Task<Result<T>>`.
- Tuple overloads for 2 to 7 values, produced by a source generator.
- `Result.Combine`, `Result.CombineAll`, `Result.CombineAsync` and `Result.CombineAllAsync` for
  independent results.
- List methods `Sequence`, `SequenceAll`, `Traverse`, `TraverseAll`, `TraverseAsync`,
  `TraverseAllAsync` and `Partition`.
- Query syntax through `Select` and `SelectMany`.
- Standard errors: `ValidationError`, `UnauthorizedError`, `ForbiddenError`, `NotFoundError`,
  `ConflictError`, `BusinessRuleError`, `RateLimitedError`, `UnavailableError`, `TimeoutError`,
  `UnexpectedError` and `AggregateError`, with `IsTransient`.
- `ResultException`, thrown by `ValueOrThrow` and `ThrowIfError`.
- Analyzers ROP001 (`ToResult()` on a value that already is a result) and ROP002 (`Result<Error>` and
  similar), with help links to their documentation.
- Railway.AspNetCore: `ToHttpResult()`, `ToHttpCreated(…)`, `error.ToHttpProblem()` and
  `AddResultProblems()` with configurable status codes.
- Documentation in `docs/`, a contacts sample built by CI, and package READMEs for NuGet.

### Changed

- **Breaking** (for builds from `main` only): `error.ToProblem()` is now `error.ToHttpProblem()`, so
  every response method reads `ToHttp…`.

[Unreleased]: https://github.com/PMinderhoud/railway/commits/main
