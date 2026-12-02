using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Railway.AspNetCore.Tests;

public sealed record class OrderDto(int Id, string Item);

public class HttpResultTests
{
    private static async Task<(int Status, string Body, HttpResponse Response)> ExecuteAsync(IResult result)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        context.Response.Body = new MemoryStream();

        await result.ExecuteAsync(context);

        context.Response.Body.Position = 0;
        string body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        return (context.Response.StatusCode, body, context.Response);
    }

    private static Result<T> Ok<T>(T value) => new(new Ok<T>(value));

    private static Result<T> Fail<T>(Error error) => new(error);

    [Fact]
    public async Task A_value_becomes_200_with_the_value_as_json()
    {
        var (status, body, _) = await ExecuteAsync(Ok(new OrderDto(7, "Book")).ToHttpResult());

        Assert.Equal(200, status);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(7, json.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("Book", json.RootElement.GetProperty("item").GetString());
    }

    [Fact]
    public async Task An_error_becomes_the_problem_response()
    {
        var (status, body, _) = await ExecuteAsync(Fail<OrderDto>(new NotFoundError("Order", 7)).ToHttpResult());

        Assert.Equal(404, status);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("not_found", json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_result_without_a_value_becomes_204()
    {
        var (status, body, _) = await ExecuteAsync(Result.Success.ToHttpResult());

        Assert.Equal(204, status);
        Assert.Empty(body);
    }

    [Fact]
    public async Task A_failed_result_without_a_value_becomes_the_problem_response()
    {
        var (status, _, _) = await ExecuteAsync(new Result(new ConflictError()).ToHttpResult());
        Assert.Equal(409, status);
    }

    [Fact]
    public async Task ToHttpCreated_gives_201_with_the_location_and_the_value()
    {
        var (status, body, response) = await ExecuteAsync(
            Ok(new OrderDto(7, "Book")).ToHttpCreated(order => $"/orders/{order.Id}"));

        Assert.Equal(201, status);
        Assert.Equal("/orders/7", response.Headers.Location.ToString());
        using var json = JsonDocument.Parse(body);
        Assert.Equal(7, json.RootElement.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task ToHttpCreated_on_an_error_does_not_build_the_location()
    {
        bool called = false;
        var (status, _, _) = await ExecuteAsync(
            Fail<OrderDto>(new ValidationError("item", "Required")).ToHttpCreated(o => { called = true; return "/x"; }));

        Assert.Equal(400, status);
        Assert.False(called);
    }

    [Fact]
    public async Task Async_chains_end_as_an_http_result()
    {
        var (okStatus, _, _) = await ExecuteAsync(await Task.FromResult(Ok(1)).ToHttpResult());
        var (createdStatus, _, _) = await ExecuteAsync(await Task.FromResult(Ok(new OrderDto(1, "Pen"))).ToHttpCreated(o => $"/orders/{o.Id}"));
        var (noContentStatus, _, _) = await ExecuteAsync(await Task.FromResult(Result.Success).ToHttpResult());
        var (problemStatus, _, _) = await ExecuteAsync(await Task.FromResult(Fail<int>(new ForbiddenError())).ToHttpResult());

        Assert.Equal(200, okStatus);
        Assert.Equal(201, createdStatus);
        Assert.Equal(204, noContentStatus);
        Assert.Equal(403, problemStatus);
    }

    [Fact]
    public async Task ToHttpAccepted_gives_202_with_or_without_a_location()
    {
        var (withValue, body, _) = await ExecuteAsync(Ok(new OrderDto(7, "Book")).ToHttpAccepted());
        Assert.Equal(202, withValue);
        Assert.Equal(7, JsonDocument.Parse(body).RootElement.GetProperty("id").GetInt32());

        var (withLocation, _, response) = await ExecuteAsync(Ok(new OrderDto(7, "Book")).ToHttpAccepted(o => $"/jobs/{o.Id}"));
        Assert.Equal(202, withLocation);
        Assert.Equal("/jobs/7", response.Headers.Location.ToString());

        var (noValue, _, _) = await ExecuteAsync(Result.Success.ToHttpAccepted());
        Assert.Equal(202, noValue);

        bool called = false;
        var (problem, _, _) = await ExecuteAsync(Fail<OrderDto>(new ConflictError()).ToHttpAccepted(o => { called = true; return "/x"; }));
        Assert.Equal(409, problem);
        Assert.False(called);

        var (onChain, _, _) = await ExecuteAsync(await Task.FromResult(Ok(1)).ToHttpAccepted(x => $"/jobs/{x}"));
        var (onChainNoValue, _, _) = await ExecuteAsync(await Task.FromResult(Result.Success).ToHttpAccepted("/jobs/1"));
        Assert.Equal((202, 202), (onChain, onChainNoValue));
    }

    [Fact]
    public async Task ToHttpResult_with_your_own_response_for_the_value()
    {
        var (status, _, response) = await ExecuteAsync(
            Ok(new OrderDto(7, "Book")).ToHttpResult(order => Results.Redirect($"/orders/{order.Id}")));

        Assert.Equal(302, status);
        Assert.Equal("/orders/7", response.Headers.Location.ToString());
    }

    [Fact]
    public async Task ToHttpResult_with_your_own_response_gives_the_problem_on_an_error()
    {
        bool called = false;
        var (status, _, _) = await ExecuteAsync(
            Fail<OrderDto>(new NotFoundError("Order", 7)).ToHttpResult(o => { called = true; return Results.Ok(); }));

        Assert.Equal(404, status);
        Assert.False(called);
    }

    [Fact]
    public async Task ToHttpResult_with_your_own_response_for_a_result_without_a_value()
    {
        var (accepted, _, _) = await ExecuteAsync(Result.Success.ToHttpResult(() => Results.Accepted()));
        var (problem, _, _) = await ExecuteAsync(new Result(new ConflictError()).ToHttpResult(() => Results.Accepted()));

        Assert.Equal(202, accepted);
        Assert.Equal(409, problem);
    }

    [Fact]
    public async Task ToHttpResult_with_your_own_response_on_an_async_chain()
    {
        var (withValue, _, _) = await ExecuteAsync(
            await Task.FromResult(Ok(1)).ToHttpResult(x => Results.Accepted($"/jobs/{x}")));
        var (withoutValue, _, _) = await ExecuteAsync(
            await Task.FromResult(Result.Success).ToHttpResult(() => Results.Accepted()));

        Assert.Equal(202, withValue);
        Assert.Equal(202, withoutValue);
    }
}
