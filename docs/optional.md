# Optional

`Optional<T>` answers "was it provided?", mainly for PATCH requests. Where `Result<T>` says whether a
step succeeded, `Optional<T>` says whether a value was given, and `null` is a valid given value:

| State | Means | In JSON |
| --- | --- | --- |
| `Unset` | not provided: keep the current value | the property is missing |
| `Set(null)` | provided as null: clear the value | `"nickname": null` |
| `Set(value)` | provided: use the value | `"nickname": "Ada"` |

```csharp
public sealed record ContactPatch(Optional<string?> Nickname, Optional<int?> Age);
```

## Making one

```csharp
Optional<string?> keep = default;      // Unset: default means "not provided"
Optional<string?> clear = null;        // Set(null)
Optional<string?> use = "Ada";         // Set("Ada")
```

A field that is never assigned is `Unset`, so a record or DTO needs nothing special.

## Reading one

A `switch` needs only the two cases, no `null` arm:

```csharp
string text = patch.Nickname switch
{
    Set<string?>(var nickname) => nickname ?? "(cleared)",
    Unset => "(unchanged)",
};
```

| Method | Gives |
| --- | --- |
| `IsSet`, `IsUnset` | which case it is |
| `TryGetValue(out var value)` | `true` and the value, which may be `null`, when it was provided |
| `ValueOr(current)` / `ValueOr(() => current)` | the provided value, or `current`: the PATCH rule "keep what is there" |
| `ValueOrDefault()` | the provided value, or `null` (`0` for an `int`) |
| `Match(set: v => …, unset: () => …)` | a plain value from either case |
| `Tap(v => …)` | runs only when provided, and returns the optional |
| `Map(v => …)` | changes a provided value; also gets `null` when that was provided |

The usual PATCH step is one line per field:

```csharp
contact.Nickname = patch.Nickname.ValueOr(contact.Nickname);
```

`ValueOrDefault()` cannot tell `Set(null)` from `Unset`: both give `null`. Where that difference
matters, and in a PATCH it usually does, use `ValueOr` or a `switch`. `ValueOr(null)` does not compile,
because `null` also fits the overload that takes a function; that is what `ValueOrDefault()` is for.

`Result` has no `TryGetValue`, because its other case carries an `Error` that would be lost. `Unset`
carries nothing, so for an `Optional` a `bool` loses nothing, and `TryGetValue(out var value)` saves
writing out the type that `is Set<string?>(var value)` needs.

## Validating one

Each check runs only when a value was provided; `Unset` passes through as a success:

| Method | Does |
| --- | --- |
| `Validate(value => Result<U>)` | checks and converts the value: `Result<Optional<U>>` |
| `Validate(value => Result)` | checks with a rule that has no value: `Result<Optional<T>>` |
| `ValidateAsync(value => Task<Result<U>>)` | the same, with an async check such as a database lookup |
| `ValidateAsync(value => Task<Result>)` | an async rule without a value, such as "this email is not taken yet" |
| `Ensure(predicate, error)` | checks a rule: `Result<Optional<T>>` |
| `EnsureAsync(predicate, error)` | the same, with an async rule |
| `NotNull(error)` | refuses a provided `null`, for a field that may be left out but not cleared |
| `Validate(validate, nullError)` | `NotNull`, then `Validate` |
| `ValidateAsync(validate, nullError)` | `NotNull`, then `ValidateAsync` |
| `ToResult(errorIfUnset)` | makes the field required: `Result<T>` |

Check every field of a PATCH at once with `Result.CombineAll`, so the client gets every problem in one
response:

```csharp
Result<(Optional<string>, Optional<Email>)> changes = Result.CombineAll(
    patch.Name.NotNull(new ValidationError("name", "Name cannot be cleared")),
    patch.Email.Validate(Email.Parse, new ValidationError("email", "Email cannot be cleared")));
```

The [PATCH recipe](recipes.md#apply-a-patch) shows a complete endpoint.

## JSON

**Reading needs nothing.** The converter comes with the type: a missing property stays `Unset`, `null`
becomes `Set(null)`. That holds for ASP.NET Core request bodies, `JsonSerializer` and
[`Railway.Http`](http.md) responses alike. `null` for an `Optional<int>`, whose value cannot be null,
is a `JsonException`; use `Optional<int?>` to allow clearing it.

**Writing needs `WithOptionalSupport()`.** An `Unset` property must be left out, because `null` means
"clear". Without the option, writing an `Unset` throws rather than send the wrong thing, and analyzer
[ROP004](analyzers/ROP004.md) warns where it sees that coming.

```csharp
builder.Services.AddOptionalJson();          // ASP.NET Core: minimal APIs and MVC

var options = new JsonSerializerOptions { TypeInfoResolver = AppJson.Default }.WithOptionalSupport();
```

To send a PATCH with `HttpClient`, take the contract from those options:

```csharp
var patchJson = options.GetTypeInfo<ContactPatch>();
await http.PatchAsJsonAsync($"contacts/{id}", patch, patchJson);
```

The [client sample](../samples/Railway.Samples.Contacts.Client/ContactsClient.cs) does this.

### Native AOT and source-generated contexts

Converters are registered without reflection. The Railway source generator registers every
`Optional<X>` it finds in your code when your assembly loads. Two things are left to you:

- **List each value type in your `JsonSerializerContext`.** A source-generated context does not look
  inside a type with its own converter, so next to the DTO it needs the types inside its Optionals.
  Analyzer [ROP005](analyzers/ROP005.md) warns about each one that is missing, and the runtime error
  names the attribute to add.

  ```csharp
  [JsonSerializable(typeof(ContactPatch))]
  [JsonSerializable(typeof(string))]
  [JsonSerializable(typeof(int?))]
  internal sealed partial class AppJson : JsonSerializerContext;
  ```

- **Register an Optional the generator cannot see**, such as `Optional<T>` in generic code, or an
  `Optional<X>` of a private or protected nested type, at startup: `OptionalJsonConverters.Register<DateOnly>();`,
  from code that can see the type. Do it before any JSON is read: System.Text.Json
  remembers a failed lookup in the options and their resolver.

## OpenAPI

Without help, an `Optional` shows up in the OpenAPI document as a required property of unknown type.
The `Railway.AspNetCore.OpenApi` package describes an `Optional<X>` property exactly like a plain `X`
property, and not as required:

```csharp
builder.Services.AddOpenApi(options => options.AddOptionalSupport());
```

## Pitfalls

- **`Optional<Optional<T>>`, `Optional<Set<T>>` and `Optional<Unset>`** mix the inner states with the
  outer ones; analyzer [ROP002](analyzers/ROP002.md) warns.
- **`default` in a constructor call means `Unset`**, also where you meant to clear: write `null` to clear.
