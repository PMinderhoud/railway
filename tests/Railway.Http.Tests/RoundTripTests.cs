using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Railway.AspNetCore;
using Railway.Http;

namespace Railway.Http.Tests;

/// <summary>An error sent with Railway.AspNetCore's ToHttpProblem() comes back as the same error through Railway.Http.</summary>
public class RoundTripTests
{
    private static async Task<Error> RoundTripAsync(Error sent)
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = "/orders/7";
        context.Response.Body = new MemoryStream();

        await sent.ToHttpProblem().ExecuteAsync(context);

        var response = new HttpResponseMessage((HttpStatusCode)context.Response.StatusCode)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://api.example/orders/7"),
            Content = new ByteArrayContent(((MemoryStream)context.Response.Body).ToArray()),
        };
        response.Content.Headers.TryAddWithoutValidation("Content-Type", context.Response.ContentType);
        if (context.Response.Headers.RetryAfter.Count > 0)
            response.Headers.TryAddWithoutValidation("Retry-After", context.Response.Headers.RetryAfter.ToString());

        var received = await response.ToResultAsync();
        return Assert.IsAssignableFrom<Error>(received.Value);
    }

    [Fact]
    public async Task A_validation_error_keeps_its_fields()
    {
        var sent = new ValidationError(new Dictionary<string, string[]>
        {
            ["email"] = ["Required"],
            ["age"] = ["Too low", "Not a number"],
        });

        var received = Assert.IsType<ValidationError>(await RoundTripAsync(sent));

        Assert.Equal(sent.Message, received.Message);
        Assert.Equal(new[] { "Required" }, received.Fields["email"]);
        Assert.Equal(new[] { "Too low", "Not a number" }, received.Fields["age"]);
    }

    [Fact]
    public async Task A_business_rule_keeps_its_rule_and_message()
    {
        var received = Assert.IsType<BusinessRuleError>(
            await RoundTripAsync(new BusinessRuleError("order.shipped", "The order has already shipped")));

        Assert.Equal("order.shipped", received.Rule);
        Assert.Equal("The order has already shipped", received.Message);
    }

    [Fact]
    public async Task A_rate_limit_keeps_its_RetryAfter()
    {
        var received = Assert.IsType<RateLimitedError>(await RoundTripAsync(new RateLimitedError(TimeSpan.FromSeconds(30))));
        Assert.Equal(TimeSpan.FromSeconds(30), received.RetryAfter);
    }

    [Theory]
    [InlineData(typeof(UnauthorizedError))]
    [InlineData(typeof(ForbiddenError))]
    [InlineData(typeof(ConflictError))]
    [InlineData(typeof(UnavailableError))]
    [InlineData(typeof(TimeoutError))]
    public async Task Standard_errors_come_back_as_their_own_type_with_their_message(Type type)
    {
        var sent = (Error)Activator.CreateInstance(type, Enumerable.Repeat<object?>(null, type.GetConstructors()[0].GetParameters().Length).ToArray())!;

        var received = await RoundTripAsync(sent);

        Assert.IsType(type, received);
        Assert.Equal(sent.Message, received.Message);
    }

    [Fact]
    public async Task A_not_found_keeps_its_message()
    {
        var received = Assert.IsType<NotFoundError>(await RoundTripAsync(new NotFoundError("Order", 7)));
        Assert.Equal("Order 7 was not found", received.Message);
    }

    [Fact]
    public async Task An_unexpected_error_comes_back_without_its_hidden_details()
    {
        var received = Assert.IsType<UnexpectedError>(
            await RoundTripAsync(new UnexpectedError(new InvalidOperationException("secret"), "secret detail")));

        Assert.DoesNotContain("secret", received.Message);
    }

    [Fact]
    public async Task An_aggregate_error_keeps_each_error()
    {
        var received = Assert.IsType<AggregateError>(
            await RoundTripAsync(new AggregateError([new ConflictError("first"), new NotFoundError("Order", 7)])));

        Assert.Equal(new[] { ("conflict", "first"), ("not_found", "Order 7 was not found") },
            received.Errors.Select(e => (e.Code, e.Message)));
    }
}
