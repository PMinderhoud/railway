# Analyzers

The `Railway` package includes analyzers that catch misuse while you type. Clicking a rule ID in
Visual Studio or Rider opens its page here. Where the fix is mechanical, the IDE offers it as a
quick fix (Ctrl+. in Visual Studio and VS Code, Alt+Enter in Rider), also for a whole document,
project or solution at once.

| Rule | Severity | Warns when | Quick fix |
| --- | --- | --- | --- |
| [ROP001](ROP001.md) | Warning | `ToResult()` would wrap something that already is a `Result`, an `Ok` or an `Error` | |
| [ROP002](ROP002.md) | Warning | a `Result<T>` holds an `Error`, an `Ok` or another `Result`, or an `Optional<T>` holds an `Optional`, `Set` or `Unset` | |
| [ROP003](ROP003.md) | Warning | a `Result`, or a task of one, is returned and then ignored | `_ = ` |
| [ROP004](ROP004.md) | Warning | a type with an `Optional` is written as JSON without `WithOptionalSupport()` | |
| [ROP005](ROP005.md) | Warning | a source-generated JSON context lacks the value type of an `Optional` | `[JsonSerializable]` |
| [ROP006](ROP006.md) | Info | a lambda in `Check` or `Bind` only checks a rule, which is what `Ensure` is for | `Ensure` |

## Changing the severity

In `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.ROP001.severity = error     # fail the build
dotnet_diagnostic.ROP002.severity = suggestion
```

To suppress one occurrence, use `#pragma warning disable ROP001` with a comment saying why.
