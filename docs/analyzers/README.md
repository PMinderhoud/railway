# Analyzers

The `Railway` package includes analyzers that catch misuse while you type. Clicking a rule ID in
Visual Studio or Rider opens its page here.

| Rule | Severity | Warns when |
| --- | --- | --- |
| [ROP001](ROP001.md) | Warning | `ToResult()` would wrap something that already is a `Result`, an `Ok` or an `Error` |
| [ROP002](ROP002.md) | Warning | a `Result<T>` holds an `Error`, an `Ok` or another `Result`, or an `Optional<T>` holds an `Optional`, `Set` or `Unset` |
| [ROP003](ROP003.md) | Warning | a `Result`, or a task of one, is returned and then ignored |
| [ROP004](ROP004.md) | Warning | a type with an `Optional` is written as JSON without `WithOptionalSupport()` |
| [ROP005](ROP005.md) | Warning | a source-generated JSON context lacks the value type of an `Optional` |

## Changing the severity

In `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.ROP001.severity = error     # fail the build
dotnet_diagnostic.ROP002.severity = suggestion
```

To suppress one occurrence, use `#pragma warning disable ROP001` with a comment saying why.
