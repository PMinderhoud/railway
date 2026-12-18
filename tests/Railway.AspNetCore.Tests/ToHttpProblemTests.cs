using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Railway.AspNetCore.Tests;

public sealed record class PaymentDeclinedError(string Reason) : BusinessRuleError("payment.declined", Reason);

public sealed record class QuotaExceededError(int Limit) : Error("quota", "Quota exceeded");

public class ToHttpProblemTests
{
    private static async Task<(int Status, JsonElement Body, HttpResponse Response)> ExecuteAsync(
        Error error, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection().AddLogging();
        configure?.Invoke(services);

        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Response.Body = new MemoryStream();

        await error.ToHttpProblem().ExecuteAsync(context);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        return (context.Response.StatusCode, document.RootElement.Clone(), context.Response);
    }

    [Theory]
    [InlineData(typeof(ValidationError), 400)]
    [InlineData(typeof(UnauthorizedError), 401)]
    [InlineData(typeof(ForbiddenError), 403)]
    [InlineData(typeof(NotFoundError), 404)]
    [InlineData(typeof(ConflictError), 409)]
    [InlineData(typeof(BusinessRuleError), 422)]
    [InlineData(typeof(RateLimitedError), 429)]
    [InlineData(typeof(UnavailableError), 503)]
    [InlineData(typeof(TimeoutError), 504)]
    [InlineData(typeof(UnexpectedError), 500)]
    public async Task Standard_errors_get_their_status(Type type, int status)
    {
        Error error = type.Name switch
        {
            nameof(ValidationError) => new ValidationError("name", "Required"),
            nameof(UnauthorizedError) => new UnauthorizedError(),
            nameof(ForbiddenError) => new ForbiddenError(),
            nameof(NotFoundError) => new NotFoundError("User", 1),
            nameof(ConflictError) => new ConflictError(),
            nameof(BusinessRuleError) => new BusinessRuleError("rule"),
            nameof(RateLimitedError) => new RateLimitedError(),
            nameof(UnavailableError) => new UnavailableError(),
            nameof(TimeoutError) => new TimeoutError(),
            _ => new UnexpectedError(),
        };

        var (actual, body, _) = await ExecuteAsync(error);

        Assert.Equal(status, actual);
        Assert.Equal(error.Code, body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_subclass_gets_its_parents_status()
    {
        var (status, body, _) = await ExecuteAsync(new PaymentDeclinedError("Card expired"));
        Assert.Equal(422, status);
        Assert.Equal("payment.declined", body.GetProperty("rule").GetString());
    }

    [Fact]
    public async Task An_app_can_register_its_own_status()
    {
        var (status, _, _) = await ExecuteAsync(
            new PaymentDeclinedError("Card expired"),
            s => s.AddResultProblems(o => o.Map<PaymentDeclinedError>(402)));
        Assert.Equal(402, status);
    }

    [Fact]
    public async Task Customize_adds_fields()
    {
        var (status, body, _) = await ExecuteAsync(
            new QuotaExceededError(100),
            s => s.AddResultProblems(o => o.Map<QuotaExceededError>(429,
                (e, p) => p.Extensions["quota"] = e.Limit)));
        Assert.Equal(429, status);
        Assert.Equal(100, body.GetProperty("quota").GetInt32());
    }

    [Fact]
    public async Task An_unregistered_error_maps_to_500_and_hides_its_message()
    {
        var (status, body, _) = await ExecuteAsync(new Error("secret", "Connection string is wrong"));
        Assert.Equal(500, status);
        Assert.Equal("Something went wrong", body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Validation_errors_include_their_fields()
    {
        var (_, body, _) = await ExecuteAsync(new ValidationError("email", "Invalid"));
        Assert.Equal("Invalid", body.GetProperty("errors").GetProperty("email")[0].GetString());
    }

    [Fact]
    public async Task RetryAfter_becomes_a_header()
    {
        var (_, _, response) = await ExecuteAsync(new UnavailableError(TimeSpan.FromSeconds(30)));
        Assert.Equal("30", response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task An_aggregate_error_lists_each_code_and_message()
    {
        var (status, body, _) = await ExecuteAsync(new AggregateError([new ConflictError("first"), new NotFoundError("Order", 7)]));

        Assert.Equal(400, status);
        var errors = body.GetProperty("errors").EnumerateArray()
            .Select(e => (e.GetProperty("code").GetString(), e.GetProperty("message").GetString()));
        Assert.Equal(new (string?, string?)[] { ("conflict", "first"), ("not_found", "Order 7 was not found") }, errors);
    }

    [Fact]
    public async Task An_aggregate_error_writes_the_details_of_each_error()
    {
        var (_, body, _) = await ExecuteAsync(new AggregateError(
        [
            new ValidationError("email", "Required"),
            new BusinessRuleError("customer.blocked"),
            new NotFoundError("Order", 7),
            new UnavailableError(TimeSpan.FromSeconds(1.2)),
        ]));

        var errors = body.GetProperty("errors");
        Assert.Equal("Required", errors[0].GetProperty("fields").GetProperty("email")[0].GetString());
        Assert.Equal("customer.blocked", errors[1].GetProperty("rule").GetString());
        Assert.Equal("Order", errors[2].GetProperty("resource").GetString());
        Assert.Equal("7", errors[2].GetProperty("id").GetString());
        Assert.Equal("int", errors[2].GetProperty("idType").GetString());
        Assert.Equal(2, errors[3].GetProperty("retryAfter").GetInt64());
    }

    [Theory]
    [InlineData(7, "7", "int")]
    [InlineData(7L, "7", "long")]
    [InlineData("007", "007", "string")]
    [InlineData(1.5, "1.5", "string")]
    public async Task A_not_found_writes_its_resource_id_and_idType(object id, string text, string idType)
    {
        var (_, body, _) = await ExecuteAsync(new NotFoundError("Order", id));

        Assert.Equal("Order", body.GetProperty("resource").GetString());
        Assert.Equal(text, body.GetProperty("id").GetString());
        Assert.Equal(idType, body.GetProperty("idType").GetString());
    }

    [Fact]
    public async Task A_guid_id_is_written_with_idType_guid()
    {
        var id = Guid.NewGuid();
        var (_, body, _) = await ExecuteAsync(new NotFoundError("Order", id));

        Assert.Equal(id.ToString(), body.GetProperty("id").GetString());
        Assert.Equal("guid", body.GetProperty("idType").GetString());
    }

    [Fact]
    public async Task An_aggregate_with_a_server_failure_is_a_500_that_hides_and_logs_it()
    {
        var crash = new InvalidOperationException("Connection string is wrong");
        var logs = new LogCollector();
        var error = new AggregateError([new ConflictError("first"), new AggregateError([new UnexpectedError(crash, "db at 10.0.0.5 refused")])]);

        var (status, body, _) = await ExecuteAsync(error, s => s.AddSingleton<ILoggerProvider>(logs));

        Assert.Equal(500, status);
        Assert.Equal("Something went wrong", body.GetProperty("title").GetString());
        Assert.False(body.TryGetProperty("errors", out _));
        Assert.DoesNotContain("10.0.0.5", body.GetRawText());
        var entry = Assert.Single(logs.Entries);
        Assert.Same(crash, entry.Exception);
        Assert.Contains("db at 10.0.0.5 refused", entry.Message);
    }

    [Fact]
    public async Task A_RetryAfter_beyond_int_seconds_stays_positive()
    {
        var (_, _, response) = await ExecuteAsync(new UnavailableError(TimeSpan.FromDays(365 * 100)));
        Assert.Equal("3153600000", response.Headers.RetryAfter.ToString());
    }

    private sealed class LogCollector : ILoggerProvider, ILogger
    {
        public List<(Exception? Exception, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((exception, formatter(state, exception)));

        public bool IsEnabled(LogLevel logLevel) => true;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public void Dispose() { }
    }

    /// <summary>
    /// Stands in for native AOT: the app's JSON options know no types at all, so nothing in the problem
    /// response may need reflection. It must use the library's source-generated contracts only.
    /// </summary>
    [Theory]
    [InlineData(typeof(AggregateError))]
    [InlineData(typeof(ValidationError))]
    [InlineData(typeof(BusinessRuleError))]
    [InlineData(typeof(NotFoundError))]
    public async Task The_problem_response_needs_no_reflection(Type type)
    {
        Error error = type.Name switch
        {
            nameof(AggregateError) => new AggregateError([new ConflictError(), new ValidationError("email", "Invalid"), new NotFoundError("Order", 7)]),
            nameof(ValidationError) => new ValidationError("email", "Invalid"),
            nameof(NotFoundError) => new NotFoundError("Order", Guid.NewGuid()),
            _ => new BusinessRuleError("order.shipped"),
        };

        var (status, body, _) = await ExecuteAsync(error, s => s.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine()));

        Assert.InRange(status, 400, 499);
        Assert.Equal(error.Code, body.GetProperty("code").GetString());
    }
}
