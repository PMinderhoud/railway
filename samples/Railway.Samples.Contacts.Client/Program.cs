using Railway;
using Railway.Samples.Contacts.Client;

// Usage: dotnet run [base address] [--flaky]
// Start the API first: dotnet run --project samples/Railway.Samples.Contacts
var baseAddress = new Uri(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? "http://localhost:5000/");
bool flaky = args.Contains("--flaky");

using var http = flaky ? new HttpClient(new FlakyHandler(failures: 2)) : new HttpClient();
http.BaseAddress = baseAddress;

var retry = new RetryOptions
{
    MaxAttempts = 4,
    OnRetry = (error, attempt, wait) =>
        Console.WriteLine($"    attempt {attempt} failed with {error.Code}, retrying in {wait.TotalMilliseconds:0} ms"),
};
var contacts = new ContactsClient(http, retry);
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var cancellationToken = timeout.Token;

Console.WriteLine($"Contacts API at {baseAddress}{(flaky ? ", with a simulated 503 on the first two requests" : "")}");

// The first call is a read, so with --flaky the two simulated 503s land on it and it is retried.
Console.WriteLine();
Console.WriteLine("Find a contact that does not exist:");
Show(await contacts.GetAsync(Guid.NewGuid(), cancellationToken));

// Create, then read back what was created: Bind runs the read only when the create succeeded.
Console.WriteLine();
Console.WriteLine("Create Ada and read her back:");
Show(await contacts.CreateAsync(new CreateContact("Ada", "Lovelace", "ada@example.com"), cancellationToken)
    .BindAsync(created => contacts.GetAsync(created.Id, cancellationToken)));

// The API checks every field and sends all problems at once; they come back as one ValidationError.
Console.WriteLine();
Console.WriteLine("Create a contact without a last name and with a bad email:");
Show(await contacts.CreateAsync(new CreateContact("Grace", null, "not-an-email"), cancellationToken));

static void Show(Result<ContactSummary> result) => result.Switch(
    contact => Console.WriteLine($"  ok: {contact.FullName} <{contact.Email}>"),
    error => Console.WriteLine(error switch
    {
        ValidationError invalid => "  invalid: " + string.Join("; ", invalid.Fields.Select(f => $"{f.Key}: {string.Join(", ", f.Value)}")),
        NotFoundError notFound => $"  not found: {notFound.Message}",
        UnavailableError => "  the API cannot be reached: is it running?",
        TimeoutError => "  the API did not answer in time",
        _ => $"  {error.Code}: {error.Message}",
    }));
