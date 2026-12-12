# Getting started

This page takes you from installing the packages to an endpoint that returns 200, 404 or 400 from one
chain. It requires .NET 11 (C# 15).

## Install

The packages are published to GitHub Packages, which needs a sign-in even for public packages.

1. Create a GitHub personal access token with the `read:packages` scope.
2. Set the environment variable `GITHUB_PACKAGES_TOKEN` to it. Keep it out of source control.
3. Add a `nuget.config` next to your solution:

   ```xml
   <configuration>
     <packageSources>
       <add key="github-pminderhoud" value="https://nuget.pkg.github.com/PMinderhoud/index.json" />
     </packageSources>
     <packageSourceCredentials>
       <github-pminderhoud>
         <add key="Username" value="YOUR_GITHUB_USERNAME" />
         <add key="ClearTextPassword" value="%GITHUB_PACKAGES_TOKEN%" />
       </github-pminderhoud>
     </packageSourceCredentials>
   </configuration>
   ```

4. Add the packages:

   ```bash
   dotnet add package Railway
   dotnet add package Railway.AspNetCore   # only for web apps
   dotnet add package Railway.Http         # only for calling an API with HttpClient
   dotnet add package Railway.AspNetCore.Components   # only for showing errors in a Blazor form
   dotnet add package Railway.AspNetCore.OpenApi   # only for Optional<T> in an OpenAPI document
   ```

`Railway` also brings the [analyzers](analyzers/README.md); there is nothing extra to install.

## A first chain

The goal: `GET /contacts/{id}` returns the contact's id, full name and email. A missing contact is a
404; a contact whose names or email are invalid is a 400 that lists every invalid field.

The types involved:

```csharp
public sealed record Contact(Guid Id, string? FirstName, string? LastName, string? Email);

public sealed record ValidContact(Guid Id, string FirstName, string LastName, string Email)
{
    public string FullName => $"{FirstName} {LastName}";
}

public sealed record ContactSummary(Guid Id, string FullName, string Email);
```

`Contact` is what is stored, and any field may be missing. `ValidContact` can only come out of
validation, so code that receives one knows the check happened.

### 1. The repository owns "not found"

```csharp
public interface IContactRepository
{
    Task<Result<Contact>> FindAsync(Guid id, CancellationToken cancellationToken = default);
}
```

EF Core's `FindAsync` returns `null` when the row does not exist. `ToResult(error)` turns that into a
result in one call:

- the contact is there: it goes on the green track as the value;
- the contact is `null`: the result is the error you passed, on the red track.

```csharp
public Task<Result<Contact>> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
    db.Contacts.FindAsync([id], cancellationToken)             // ValueTask<Contact?>
        .ToResult(new NotFoundError("Contact", id));           // Task<Result<Contact>>: the contact, or the NotFoundError
```

Because the repository decides what "missing" means, every caller gets the same `NotFoundError`.
Without the error argument, `ToResult()` would keep `null` as a successful value (a `Result<Contact?>`).

### 2. The rules live in one pure method

```csharp
public static class ContactValidator
{
    public static Result<ValidContact> Validate(Contact contact) =>
        Result.CombineAll(
                Required(contact.FirstName, "firstName", "First name"),
                Required(contact.LastName, "lastName", "Last name"),
                ValidEmail(contact.Email))
            .Map((firstName, lastName, email) =>
                new ValidContact(contact.Id, firstName, lastName, email));

    private static Result<string> Required(string? value, string field, string displayName) =>
        string.IsNullOrWhiteSpace(value)
            ? new ValidationError(field, $"{displayName} is required")
            : value.Trim();

    private static Result<string> ValidEmail(string? value) =>
        MailAddress.TryCreate(value, out var address)
            ? address.Address
            : new ValidationError("email", "Email address is not valid");
}
```

- `Result.CombineAll` runs all three checks and collects every error, merged into one
  `ValidationError`. `Result.Combine` would stop at the first.
- `Map` unpacks the three validated values into separate parameters.
- `: value.Trim()` returns a plain `string`: it converts to the green track by itself.

### 3. The service only chains the steps

```csharp
public sealed class ContactService(IContactRepository contacts)
{
    public Task<Result<ContactSummary>> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default) =>
        contacts.FindAsync(id, cancellationToken)
            .Bind(ContactValidator.Validate)
            .Map(contact => new ContactSummary(contact.Id, contact.FullName, contact.Email));
}
```

If the contact is not found, validation never runs and the `NotFoundError` comes through unchanged.

### 4. The endpoint returns the chain

```csharp
builder.Services.AddProblemDetails();
builder.Services.AddResultProblems();

app.MapGet("/contacts/{id:guid}", (Guid id, ContactService service, CancellationToken cancellationToken) =>
    service.GetSummaryAsync(id, cancellationToken).ToHttpResult());
```

A contact with no last name and no email gives:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more fields are invalid",
  "status": 400,
  "errors": {
    "lastName": [ "Last name is required" ],
    "email": [ "Email address is not valid" ]
  },
  "code": "validation",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

The complete code, including a `POST` that returns 201 Created, is in the
[contacts sample](../samples/Railway.Samples.Contacts).

## Next

- [Concepts](concepts.md): what a `Result` is and how values and errors become one.
- [Methods](methods.md): every step you can put in a chain.
