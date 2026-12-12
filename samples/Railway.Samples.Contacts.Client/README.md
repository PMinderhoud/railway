# Contacts client sample

A console app that calls the [contacts API](../Railway.Samples.Contacts) through `Railway.Http`. Every
call returns a `Result`: the value, or the error the API sent, as the same error type the API used.

```bash
dotnet run --project samples/Railway.Samples.Contacts                  # the API, on http://localhost:5000
dotnet run --project samples/Railway.Samples.Contacts.Client           # in a second terminal
dotnet run --project samples/Railway.Samples.Contacts.Client -- --flaky
```

```text
Find a contact that does not exist:
    attempt 1 failed with unavailable, retrying in 1000 ms
    attempt 2 failed with unavailable, retrying in 1000 ms
  not found: Contact 3d60bafa-… was not found

Create Ada and read her back:
  ok: Ada Lovelace <ada@example.com>

Create a contact without a last name and with a bad email:
  invalid: lastName: Last name is required; email: Email address is not valid

Create Alan, then change only his email:
  ok: Alan Turing <alan@turing.dev>

Try to clear Alan's first name:
  invalid: firstName: First name is required
```

That is the output with `--flaky`, which answers the first two requests with a simulated 503 and
`Retry-After: 1`, so the retry is visible. Without it, the retry lines are missing. Pass another base
address as the first argument.

What to look at, in [`ContactsClient.cs`](ContactsClient.cs):

- **A read is retried**: `Result.RetryAsync` repeats it while it fails with a transient error, such as a
  503 or a connection that cannot be made, and waits as long as `Retry-After` asks.
- **Each attempt has a time limit**: `Result.TimeoutAsync` inside the retry turns a slow attempt into a
  `TimeoutError`, which is retried too.
- **A create is not retried**: when the connection drops after the API saved the contact, a second
  attempt would create it twice.
- **Errors keep their type**: the 404 comes back as a `NotFoundError`, the 400 as one `ValidationError`
  with every field, so [`Program.cs`](Program.cs) can `switch` on them.
- **JSON is source-generated**, so the client also works with native AOT.
- **The same create in a Blazor form**: [`ContactForm.razor`](ContactForm.razor) calls `CreateAsync` and
  passes a failure to `RailwayValidator`, which puts "Last name is required" under the last name input and
  a 503 in the summary. The console app does not render it; CI compiles it, so it matches the library.

With the API stopped, the reads end with "did not answer in time" rather than "cannot be reached": on
Windows a refused connection to `localhost` takes about two seconds, and each attempt is limited to
two. The create has no time limit, so it reports that the API cannot be reached.
