using Railway;
using Railway.AspNetCore;
using Railway.Samples.Contacts;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddResultProblems();
builder.Services.AddOptionalJson();   // responses with an Optional leave Unset out; reading a PATCH needs nothing
builder.Services.AddSingleton<IContactRepository, InMemoryContactRepository>();
builder.Services.AddScoped<ContactService>();

var app = builder.Build();

// GET /contacts/{id}: 200 with the summary, 404 when it does not exist,
// 400 with every invalid field when the stored contact is incomplete.
app.MapGet("/contacts/{id:guid}", (Guid id, ContactService service, CancellationToken cancellationToken) =>
    service.GetSummaryAsync(id, cancellationToken).ToHttpResult())
    .ProducesError<NotFoundError>()
    .ProducesError<ValidationError>();

// POST /contacts: 201 with a Location header, or 400 listing every invalid field.
app.MapPost("/contacts", (CreateContact command, ContactService service, CancellationToken cancellationToken) =>
    service.CreateAsync(command, cancellationToken).ToHttpCreated(contact => $"/contacts/{contact.Id}"))
    .ProducesError<ValidationError>()
    .ProducesError<ConflictError>();

// PATCH /contacts/{id}: 200 with the summary. A field left out keeps its value; null clears it.
// 404 when the contact does not exist, 400 when the result would be invalid, such as a cleared first name.
app.MapPatch("/contacts/{id:guid}", (Guid id, ContactPatch patch, ContactService service, CancellationToken cancellationToken) =>
    service.UpdateAsync(id, patch, cancellationToken).ToHttpResult())
    .ProducesError<NotFoundError>()
    .ProducesError<ValidationError>();

app.Run();
