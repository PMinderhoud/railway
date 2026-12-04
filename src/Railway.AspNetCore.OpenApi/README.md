# Railway.AspNetCore.OpenApi

OpenAPI support for [Railway](https://github.com/PMinderhoud/railway)'s `Optional<T>`, for apps that use
`Microsoft.AspNetCore.OpenApi`. An `Optional<T>` property is described exactly like a plain `T` property,
and it is not listed as required, because leaving it out is the point of a PATCH.

```csharp
using Railway.AspNetCore.OpenApi;

builder.Services.AddOpenApi(options => options.AddOptionalSupport());
```

| Property | Described as |
| --- | --- |
| `Optional<string?>` | a string that may be `null`, not required |
| `Optional<string>` | a string, not required |
| `Optional<int?>` | an integer that may be `null`, not required |
| `Optional<Address>` | a reference to `Address`, not required |

Without it, every `Optional` shows up as a required property of unknown type.

Requires .NET 11, `Microsoft.AspNetCore.OpenApi` and the `Railway` package. A separate package, so that
`Railway.AspNetCore` has no dependency on OpenAPI.
