# Railway.AspNetCore.Components

Blazor integration for [Railway](https://github.com/PMinderhoud/railway): show an `Error` in an `EditForm`.
Each field of a `ValidationError` appears under its input, and every other error in the `ValidationSummary`.

```razor
@using Railway.AspNetCore.Components

<EditForm Model="model" OnValidSubmit="SaveAsync">
    <DataAnnotationsValidator />
    <RailwayValidator @ref="railway" />

    <InputText @bind-Value="model.Email" />
    <ValidationMessage For="() => model.Email" />

    <ValidationSummary Model="model" />
</EditForm>

@code {
    RailwayValidator railway = default!;

    async Task SaveAsync() => (await Contacts.CreateAsync(model)).Switch(
        created => Navigation.NavigateTo($"/contacts/{created.Id}"),
        error => railway.Show(error));
}
```

A field `"email"` from the API goes to `model.Email`. A name that is not a plain identifier, such as
`"address.city"`, and any other error, such as a `ConflictError`, become a message for the whole form. A
field's message disappears when the field changes, and all of them on the next submit.

Requires .NET 11 and the `Railway` package. It works in Blazor WebAssembly, Server and static rendering, and
uses no reflection, so it adds no trim or AOT warnings of its own.
