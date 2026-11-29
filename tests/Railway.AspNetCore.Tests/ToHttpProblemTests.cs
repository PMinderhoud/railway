using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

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
}
