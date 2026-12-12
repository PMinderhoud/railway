# Blazor forms

The `Railway.AspNetCore.Components` package shows an `Error` in an `EditForm`. Each field of a
`ValidationError` appears under its input, the way `DataAnnotationsValidator` shows its own messages,
and every other error appears in the `ValidationSummary`. With [`Railway.Http`](http.md) on the client
and [`Railway.AspNetCore`](aspnetcore.md) on the server, a validation error travels from the API to the
form without code of your own to translate it.

```bash
dotnet add package Railway.AspNetCore.Components
```

It works in Blazor WebAssembly, Server and static rendering, and in a MAUI Blazor app.

## In a form

Put `RailwayValidator` inside the `EditForm`, next to `DataAnnotationsValidator`, and keep a reference
to it with `@ref`. When a call fails, pass the error to `Show`:

```razor
@using Railway.AspNetCore.Components

<EditForm Model="model" OnValidSubmit="SaveAsync">
    <DataAnnotationsValidator />
    <RailwayValidator @ref="railway" />

    <InputText @bind-Value="model.FirstName" />
    <ValidationMessage For="() => model.FirstName" />

    <InputText @bind-Value="model.Email" />
    <ValidationMessage For="() => model.Email" />

    <ValidationSummary Model="model" />
</EditForm>

@code {
    private readonly ContactFormModel model = new();
    private RailwayValidator railway = default!;

    private async Task SaveAsync() =>
        (await Contacts.CreateAsync(model.ToCommand(), CancellationToken.None)).Switch(
            created => Navigation.NavigateTo($"/contacts/{created.Id}"),
            error => railway.Show(error));
}
```

The [client sample](../samples/Railway.Samples.Contacts.Client/ContactForm.razor) has the complete form.

## Where each error goes

| Error | Shown |
| --- | --- |
| `ValidationError`, a field such as `"email"` | under `<ValidationMessage For="() => model.Email" />` |
| `ValidationError`, a field such as `"address.city"`, `"items[0]"` or `""` | for the whole form |
| `ValidationError` without fields | its message, for the whole form |
| `AggregateError` | each of its errors, by these same rules |
| `UnexpectedError` | "Something went wrong", for the whole form: its own message is for logs |
| any other error, such as `ConflictError` or `UnavailableError` | its message, for the whole form |

A message for the whole form is one for `new FieldIdentifier(model, "")`. `<ValidationSummary Model="model" />`
shows only those; `<ValidationSummary />` without `Model` shows every message of the form, the field
messages included.

A field name goes to the property of the same name with its first letter in upper case, so `"email"`
becomes `Email` and `"firstName"` becomes `FirstName`. That matches the camelCase names that
`Railway.AspNetCore` and the JSON web defaults send. The component uses no reflection: it does not check
that the model has the property, and it does not look inside nested objects, so it adds no trim or AOT
warnings of its own. A name that is not a plain identifier therefore goes to the whole form. (Blazor itself
still sets component parameters by reflection, and the native AOT compiler warns about that in any app that
renders components.)

## When the messages go away

- **Changing a field** removes the server's message for that field. The other messages stay.
- **Submitting again** removes all of them, before the form is validated, so a message from the last
  attempt never blocks the next one. That is when the form is validated, so it holds with `OnValidSubmit`
  and `OnInvalidSubmit`. With `OnSubmit`, call `editContext.Validate()` or `Clear()` yourself.
- **`Show`** replaces what an earlier call showed, and **`Clear()`** removes everything the component shows.

The messages of `DataAnnotationsValidator`, or of any other validator, stay as they are: each validator
has its own message store.

## Other names and messages

Two parameters change the defaults:

| Parameter | Use it to |
| --- | --- |
| `FieldName` | map a field name to a property the model calls differently, or return `null` to show it for the whole form |
| `Message` | change the message for an error that is not about one field, for instance to translate it |

Each default is public, so a lambda can handle its own cases and fall back to it:

```razor
<RailwayValidator @ref="railway"
                  FieldName="@(field => field == "emailAddress" ? "Email" : RailwayValidator.DefaultFieldName(field))"
                  Message="@(error => error.IsTransient ? "Please try again later" : RailwayValidator.DefaultMessage(error))" />
```

Use `FieldName` also for a field the model does not have, when the form uses
`<ValidationSummary Model="model" />`: return `null` for it, so its message shows for the whole form
instead of under an input that is not there.
