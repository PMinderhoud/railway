# Notes for coding agents

Railway is a Railway-Oriented-Programming library for C# 15 and .NET 11, built on union types. Start with
[docs/concepts.md](docs/concepts.md) for the ideas, and [docs/methods.md](docs/methods.md) for the API.

## Build and test

```bash
dotnet build Railway.slnx -c Release -warnaserror
dotnet test Railway.slnx -c Release --no-build
```

- Fix every warning: the samples and the AOT test build with warnings as errors, and an analyzer warning in the
  samples means the documented usage drifted from the library.
- `tests/Railway.AotTests` is published with native AOT in CI. The libraries are `IsAotCompatible`: no reflection,
  and JSON goes through source-generated contracts.
- The shell may be Windows PowerShell 5.1, which has no `&&`: chain commands with `;`, or run them one at a time.

## Layout

- `src/Railway`: `Result<T>`, `Result`, `Error` and its standard subtypes, `Optional<T>`, and the Railway methods.
- `src/Railway.AspNetCore`, `src/Railway.AspNetCore.Components`, `src/Railway.AspNetCore.OpenApi`,
  `src/Railway.Http`: integrations.
- `src/Railway.Generators`: the analyzers (ROP rules) and source generators. It targets netstandard2.0, so it can't
  use .NET 11 APIs, and new rules go in `AnalyzerReleases.Unshipped.md`.
- `src/Railway.CodeFixes`: the IDE quick fixes for the ROP rules, apart from the analyzers because they need Workspaces.
- `samples/`: a Minimal API and its client, which the docs point to. Keep them compiling as the API changes.

## C# 15

- `Result<T>` and `Result` are `readonly union` types. A default value holds neither case, so a switch on a result
  ends in `null => throw ResultInternal.Empty()` as an expression.
- Switch statements on a result end in `default:`, not `case null:`. SDK 11.0.100 emits invalid IL for the
  `case null:` form (see the comment in [src/Railway/Result.cs](src/Railway/Result.cs)). Keep `default:` until the
  SDK in `global.json` is 11.0.101 or later.
- C# 15 and .NET 11 are newer than most training data. Compile a small test before you decide a feature exists or
  doesn't.

## Changes

- Add a test for every behaviour change, next to the existing tests for that type.
- Update the matching page in `docs/` and add a line under `## [Unreleased]` in [CHANGELOG.md](CHANGELOG.md).
- Releases are made by pushing a `vX.Y.Z` tag on main ([docs/releasing.md](docs/releasing.md)). The maintainer
  tags; don't create or push tags.
