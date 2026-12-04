using System.Text.Json.Serialization;
using Railway;
using Railway.AotTests;
using Railway.AspNetCore;
using Railway.Http;

int failures = 0;

void Check(string name, bool passed, object? actual = null)
{
    if (!passed)
        failures++;
    Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {name}{(passed ? "" : $" (got: {actual})")}");
}

// CI passes --require-native, so a run on the JIT can never pass for the native one. RuntimeFeature says nothing
// here: PublishAot turns IsDynamicCodeSupported off on the JIT too. Native code has no managed DLL beside it.
if (args.Contains("--require-native"))
    Check("runs as native code", !File.Exists(Path.Combine(AppContext.BaseDirectory, "Railway.dll")));

await CheckChains();
await CheckHttp(addProblemDetails: true);
await CheckHttp(addProblemDetails: false);
await CheckOptional();

Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} check(s) failed.");
return failures == 0 ? 0 : 1;

async Task CheckChains()
{
    Result<int> two = 2;
    var tuple = two.Combine(x => (Result<string>)$"n{x}").Map((x, text) => $"{text}:{x}");
    Check("tuple chain", tuple.ValueOr("") == "n2:2");

    var query = from a in two from b in (Result<int>)3 select a * b;
    Check("query syntax", query.ValueOr(0) == 6);

    Result<int> missing = new NotFoundError("Order", 1);
    Check("typed Recover", missing.Recover((NotFoundError e) => 7).ValueOr(0) == 7);

    int attempts = 0;
    var retried = await Result.RetryAsync(
        ct => Result.TimeoutAsync(
            async t =>
            {
                if (++attempts < 2)
                    await Task.Delay(Timeout.Infinite, t);
                return (Result<int>)attempts;
            },
            TimeSpan.FromMilliseconds(50), ct),
        new RetryOptions { BaseDelay = TimeSpan.Zero });
    Check("retry after a timeout", retried.ValueOr(0) == 2);

    var parallel = await new[] { 1, 2, 3 }.TraverseParallelAsync(x => Task.FromResult((Result<int>)(x * 10)), maxDegreeOfParallelism: 2);
    Check("parallel traverse", parallel.Match(v => v.SequenceEqual([10, 20, 30]), _ => false));
}

async Task CheckHttp(bool addProblemDetails)
{
    string mode = addProblemDetails ? "with AddProblemDetails" : "without AddProblemDetails";
    var builder = WebApplication.CreateSlimBuilder();
    builder.Logging.ClearProviders();
    builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJson.Default));
    builder.Services.AddResultProblems(o => o.Map<PaymentDeclinedError>(402));
    if (addProblemDetails)
        builder.Services.AddProblemDetails();

    await using var app = builder.Build();
    app.Urls.Add("http://127.0.0.1:0");
    Map(app);
    await app.StartAsync();
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

    Task<Result<Order>> Get(string path) => http.GetAsync(path).ToResultAsync(AppJson.Default.Order);

    async Task<Error?> ErrorOf(string path) => (await Get(path)).Match(_ => (Error?)null, error => error);

    var expected = new Order(7, "Book");
    foreach (string path in new[] { "/ok", "/typed/ok", "/created", "/typed/created", "/accepted", "/typed/accepted" })
    {
        var result = await Get(path);
        Check($"{path} {mode}", result.Match(order => order == expected, _ => false), result.Match(o => o.ToString(), e => e.ToString()));
    }

    foreach (string path in new[] { "/none", "/typed/none" })
        Check($"{path} {mode}", (await http.GetAsync(path).ToResultAsync()).IsOk);

    Check($"file {mode}", await http.GetStringAsync("/typed/file") == "a;b");

    var validation = await ErrorOf("/error/validation");
    Check($"validation fields {mode}", validation is ValidationError v && v.Fields["email"][0] == "Required", validation);

    var rule = await ErrorOf("/error/rule");
    Check($"business rule {mode}", rule is BusinessRuleError { Rule: "order.shipped" }, rule);

    var aggregate = await ErrorOf("/error/aggregate");
    Check($"aggregate {mode}", aggregate is AggregateError { Errors.Count: 2 }, aggregate);

    var limited = await ErrorOf("/error/limited");
    Check($"Retry-After {mode}", limited is RateLimitedError r && r.RetryAfter == TimeSpan.FromSeconds(30), limited);

    var notFound = await ErrorOf("/typed/error");
    Check($"typed not found {mode}", notFound is NotFoundError { Message: "Order 7 was not found" }, notFound);

    var unexpected = await ErrorOf("/error/unexpected");
    Check($"unexpected {mode}", unexpected is UnexpectedError && !unexpected.Message.Contains("secret"), unexpected);

    using var declined = await http.GetAsync("/error/declined");
    Check($"own mapping {mode}", (int)declined.StatusCode == 402, declined.StatusCode);
}

async Task CheckOptional()
{
    var builder = WebApplication.CreateSlimBuilder();
    builder.Logging.ClearProviders();
    builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJson.Default));
    builder.Services.AddOptionalJson();

    await using var app = builder.Build();
    app.Urls.Add("http://127.0.0.1:0");
    app.MapPatch("/contacts", (ContactPatch patch) => $"{Case(patch.Nickname)} {Case(patch.Age)}");
    app.MapGet("/contacts", () => new ContactPatch("Ada", default));
    await app.StartAsync();
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

    async Task<string> Patch(string json) =>
        await (await http.PatchAsync("/contacts", new StringContent(json, System.Text.Encoding.UTF8, "application/json"))).Content.ReadAsStringAsync();

    Check("Optional: a missing property is Unset", await Patch("{}") == "Unset Unset");
    Check("Optional: null is Set(null)", await Patch("""{"nickname":null}""") == "Set(null) Unset");
    Check("Optional: a value is Set", await Patch("""{"nickname":"Ada","age":36}""") == "Set(Ada) Set(36)");
    Check("Optional: AddOptionalJson leaves Unset out", await http.GetStringAsync("/contacts") == """{"nickname":"Ada"}""");

    var read = await http.GetAsync("/contacts").ToResultAsync(AppJson.Default.ContactPatch);
    Check("Optional: Railway.Http reads it back", read.Match(p => $"{Case(p.Nickname)} {Case(p.Age)}", e => e.Code) == "Set(Ada) Unset");

    var options = new System.Text.Json.JsonSerializerOptions { TypeInfoResolver = AppJson.Default }.WithOptionalSupport();
    Check("Optional: WithOptionalSupport on a context", System.Text.Json.JsonSerializer.Serialize(new ContactPatch(null, 5), (System.Text.Json.Serialization.Metadata.JsonTypeInfo<ContactPatch>)options.GetTypeInfo(typeof(ContactPatch))) == """{"Nickname":null,"Age":5}""");
}

static string Case<T>(Optional<T> optional) => optional switch
{
    Set<T>(var value) => $"Set({value?.ToString() ?? "null"})",
    Unset => "Unset",
};

static void Map(WebApplication app)
{
    Result<Order> order = new Order(7, "Book");

    app.MapGet("/ok", () => order.ToHttpResult());
    app.MapGet("/created", () => order.ToHttpCreated(o => $"/orders/{o.Id}"));
    app.MapGet("/accepted", () => order.ToHttpAccepted(o => $"/jobs/{o.Id}"));
    app.MapGet("/none", () => Result.Success.ToHttpResult());

    app.MapGet("/typed/ok", () => order.ToTypedHttpResult()).ProducesError<NotFoundError>();
    app.MapGet("/typed/created", () => order.ToTypedHttpCreated(o => $"/orders/{o.Id}"));
    app.MapGet("/typed/accepted", () => order.ToTypedHttpAccepted());
    app.MapGet("/typed/none", () => Task.FromResult(Result.Success).ToTypedHttpResult());
    app.MapGet("/typed/file", () => order.ToTypedHttpResult(_ => TypedResults.File("a;b"u8.ToArray(), "text/csv")));
    app.MapGet("/typed/error", () => Task.FromResult((Result<Order>)new NotFoundError("Order", 7)).ToTypedHttpResult());

    app.MapGet("/error/validation", () => new ValidationError("email", "Required").ToHttpProblem());
    app.MapGet("/error/rule", () => new BusinessRuleError("order.shipped").ToHttpProblem());
    app.MapGet("/error/aggregate", () => new AggregateError([new ConflictError(), new TimeoutError()]).ToHttpProblem());
    app.MapGet("/error/limited", () => new RateLimitedError(TimeSpan.FromSeconds(30)).ToHttpProblem());
    app.MapGet("/error/unexpected", () => new UnexpectedError(new InvalidOperationException("secret"), "secret").ToHttpProblem());
    app.MapGet("/error/declined", () => new PaymentDeclinedError("Card expired").ToHttpProblem());
}

namespace Railway.AotTests
{
    public sealed record class Order(int Id, string Item);

    public sealed record class PaymentDeclinedError(string Reason) : BusinessRuleError("payment.declined", Reason);

    public sealed record class ContactPatch(Optional<string?> Nickname, Optional<int?> Age);

    // A source-generated context does not look inside an Optional, so the value types are listed themselves.
    [JsonSerializable(typeof(ContactPatch))]
    [JsonSerializable(typeof(string))]
    [JsonSerializable(typeof(int?))]
    [JsonSerializable(typeof(Order))]
    [JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
    internal sealed partial class AppJson : JsonSerializerContext;
}
