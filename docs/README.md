# Railway documentation

Railway is Railway Oriented Programming for C# 15: every step returns a `Result`, which travels on
the green track (`Ok`) until a step fails and switches it to the red track (`Error`).

| Page | Read it when you want to… |
| --- | --- |
| [Getting started](getting-started.md) | install the packages and write a first chain, end to end |
| [Concepts](concepts.md) | understand the types, how values and errors become results, and the pitfalls |
| [Methods](methods.md) | find the method for a step: transform, fail, recover, combine, leave the railway |
| [Lists](lists.md) | turn a list of values or results into one result |
| [Recipes](recipes.md) | solve a common task: validation, 404s, fallbacks, retries, exceptions, batches |
| [Errors](errors.md) | pick a standard error, define your own, handle transient errors and exceptions |
| [ASP.NET Core](aspnetcore.md) | return a chain from an endpoint and control the status codes |
| [HttpClient](http.md) | call an API and get its response, or its error, as a `Result` |
| [Blazor forms](blazor.md) | show an error in an `EditForm`, each field under its input |
| [Optional](optional.md) | take a PATCH: tell a field left out from one cleared, and send or describe it |
| [Analyzers](analyzers/README.md) | understand a ROP warning and fix it |
| [Releasing](releasing.md) | publish a new version (maintainers) |

The [contacts sample](../samples/Railway.Samples.Contacts) is a complete Minimal API that uses all of
this. The [client sample](../samples/Railway.Samples.Contacts.Client) calls it through
`Railway.Http`. CI builds both, so their code always matches the current library.
