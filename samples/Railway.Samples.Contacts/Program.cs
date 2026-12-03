using Railway;
using Railway.AspNetCore;
using Railway.Samples.Contacts;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddResultProblems();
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

app.Run();
