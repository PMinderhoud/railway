# Contacts sample

A Minimal API that uses Railway the way an app would. CI builds it with the solution, so it keeps
compiling as the library changes; the docs point here for complete code.

```bash
dotnet run --project samples/Railway.Samples.Contacts
```

| Request | Response |
| --- | --- |
| `POST /contacts` with all fields | 201 Created, Location `/contacts/{id}` |
| `POST /contacts` with a missing last name and a bad email | 400, one validation problem listing both fields |
| `GET /contacts/{id}` for a known id | 200 with id, full name and email |
| `GET /contacts/{id}` for an unknown id | 404 problem response |

What to look at:

- [`Contacts.cs`](Contacts.cs): the repository returns `NotFoundError` and `ConflictError` itself,
  the validator collects every error with `Result.CombineAll`, and the service only chains the steps.
- [`Program.cs`](Program.cs): each endpoint returns its chain with `ToHttpResult()` or
  `ToHttpCreated(...)`, and names the errors it can give with `ProducesError<…>()`, so
  OpenAPI lists only those.
- The analyzers are on: the project references `Railway.Generators` as an analyzer, as a package
  reference to `Railway` would.
- The [client sample](../Railway.Samples.Contacts.Client) calls this API through `Railway.Http`.
