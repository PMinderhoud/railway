# Railway

Railway Oriented Programming for C# 15, built on union types. Every step returns a `Result`, and the
methods move it along one of two tracks, so you never write `if (error) return` after each call.

```csharp
app.MapGet("/profiles/{id:guid}", (Guid id, IUserRepository users) =>
    users.FindAsync(id)                                        // Task<Result<User>>, NotFoundError if missing
        .Ensure(user => user.IsActive, new BusinessRuleError("user.inactive"))
        .Combine(user => FindAddress(user.Id))
        .Map((user, address) => new ProfileDto(user, address))
        .ToHttpResult());                                      // 200 with the dto, or a ProblemDetails response
```

- **Unions, not lookalikes**: `Result<T>` is a real C# 15 union of `Ok<T>` and `Error`, so a `switch`
  over it is checked for every case.
- **Errors you can act on**: standard errors such as `NotFoundError` and `ValidationError` carry a
  stable code, map to an HTTP status, and say whether a retry may help.
- **Tuples that unpack**: `Combine` collects up to 7 values, and the next step gets them as separate
  parameters.
- **Analyzers included**: they catch the mistakes that compile but turn a failure into a success.

Requires .NET 11 (C# 15).

## Install

```bash
dotnet add package Railway
dotnet add package Railway.AspNetCore   # for web apps
dotnet add package Railway.Http         # for calling an API with HttpClient
dotnet add package Railway.AspNetCore.Components   # for showing errors in a Blazor form
dotnet add package Railway.AspNetCore.OpenApi   # for Optional<T> in an OpenAPI document
```

The packages are on GitHub Packages, which needs a one-time `nuget.config` and token; see
[Getting started](docs/getting-started.md#install).

| Package | What it holds |
| --- | --- |
| `Railway` | `Result<T>`, `Result`, `Ok`, `Error` and the standard errors, every chain method, `Optional<T>` for PATCH, analyzers ROP001 to ROP005 |
| `Railway.AspNetCore` | `ToHttpResult()` / `ToHttpCreated(…)` to end a chain as a response, `error.ToHttpProblem()`, `AddResultProblems()` for status codes |
| `Railway.Http` | `ToResultAsync()` on an `HttpClient` response: the value, or the matching error from the status and ProblemDetails body |
| `Railway.AspNetCore.Components` | `RailwayValidator`: shows an `Error` in a Blazor `EditForm`, each `ValidationError` field under its input |
| `Railway.AspNetCore.OpenApi` | `AddOptionalSupport()`: describes `Optional<T>` properties in the OpenAPI document |

## Documentation

| | |
| --- | --- |
| [Getting started](docs/getting-started.md) | install, then a first chain from repository to endpoint |
| [Concepts](docs/concepts.md) | the two tracks, the types, making results, the pitfalls |
| [Methods](docs/methods.md) | which method for which step, async chains, query syntax |
| [Lists](docs/lists.md) | `Sequence`, `Traverse`, `Partition` and their variants |
| [Recipes](docs/recipes.md) | validation, 404s, fallbacks, retries, exceptions, batches, step by step |
| [Errors](docs/errors.md) | the standard errors, your own errors, transient errors, exceptions |
| [ASP.NET Core](docs/aspnetcore.md) | ending an endpoint, the problem response, status codes |
| [HttpClient](docs/http.md) | calling an API: the response as a `Result`, status codes, retries |
| [Blazor forms](docs/blazor.md) | `RailwayValidator`: an error in an `EditForm`, each field under its input |
| [Optional](docs/optional.md) | `Optional<T>` for PATCH: provided, cleared or left out; JSON, AOT and OpenAPI |
| [Analyzers](docs/analyzers/README.md) | what ROP001 to ROP005 catch and how to fix it |

The [contacts sample](samples/Railway.Samples.Contacts) is a complete Minimal API, and the
[client sample](samples/Railway.Samples.Contacts.Client) calls it through `Railway.Http` with retries and
time limits. CI builds both, so they always match the current library.

## Contributing

```bash
dotnet build Railway.slnx
dotnet test Railway.slnx
```

The tuple overloads come from the source generator in `src/Railway.Generators`: edit its templates,
never the generated code. Releases are made by pushing a version tag; see
[Releasing](docs/releasing.md).

## License

[MIT](LICENSE)
