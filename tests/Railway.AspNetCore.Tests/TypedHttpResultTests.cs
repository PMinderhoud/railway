using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Railway.AspNetCore.Tests;

public class TypedHttpResultTests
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
        return (context.Response.StatusCode, await new StreamReader(context.Response.Body).ReadToEndAsync(), context.Response);
    }

    private static Result<T> Ok<T>(T value) => new(new Railway.Ok<T>(value));

    private static Result<T> Fail<T>(Error error) => new(error);

    /// <summary>The response types an endpoint declares, as OpenAPI reads them.</summary>
    private static List<IProducesResponseTypeMetadata> Responses(Delegate handler, Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        configure?.Invoke(builder.Services);
        var app = builder.Build();
        app.MapGet("/test", handler);
        return ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .SelectMany(endpoint => endpoint.Metadata.OfType<IProducesResponseTypeMetadata>())
            .ToList();
    }

    [Fact]
    public async Task The_typed_responses_are_the_same_as_the_untyped_ones()
    {
        var (ok, okBody, _) = await ExecuteAsync(Ok(new OrderDto(7, "Book")).ToTypedHttpResult());
        Assert.Equal(200, ok);
        Assert.Equal(7, JsonDocument.Parse(okBody).RootElement.GetProperty("id").GetInt32());

        var (created, _, response) = await ExecuteAsync(Ok(new OrderDto(7, "Book")).ToTypedHttpCreated(o => $"/orders/{o.Id}"));
        Assert.Equal(201, created);
        Assert.Equal("/orders/7", response.Headers.Location.ToString());

        var (noContent, _, _) = await ExecuteAsync(Result.Success.ToTypedHttpResult());
        Assert.Equal(204, noContent);

        var (problem, problemBody, _) = await ExecuteAsync(Fail<OrderDto>(new NotFoundError("Order", 7)).ToTypedHttpResult());
        Assert.Equal(404, problem);
        Assert.Equal("not_found", JsonDocument.Parse(problemBody).RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_typed_results_work_on_an_async_chain()
    {
        var (ok, _, _) = await ExecuteAsync(await Task.FromResult(Ok(1)).ToTypedHttpResult());
        var (created, _, _) = await ExecuteAsync(await Task.FromResult(Ok(new OrderDto(1, "Pen"))).ToTypedHttpCreated(o => $"/orders/{o.Id}"));
        var (noContent, _, _) = await ExecuteAsync(await Task.FromResult(Result.Success).ToTypedHttpResult());
        var (problem, _, _) = await ExecuteAsync(await Task.FromResult(new Result(new ConflictError())).ToTypedHttpResult());

        Assert.Equal((200, 201, 204, 409), (ok, created, noContent, problem));
    }

    [Fact]
    public async Task ToTypedHttpAccepted_gives_202_with_or_without_a_location()
    {
        var (withValue, body, _) = await ExecuteAsync(Ok(new OrderDto(7, "Book")).ToTypedHttpAccepted());
        Assert.Equal(202, withValue);
        Assert.Equal(7, JsonDocument.Parse(body).RootElement.GetProperty("id").GetInt32());

        var (withLocation, _, response) = await ExecuteAsync(Ok(new OrderDto(7, "Book")).ToTypedHttpAccepted(o => $"/jobs/{o.Id}"));
        Assert.Equal(202, withLocation);
        Assert.Equal("/jobs/7", response.Headers.Location.ToString());

        var (noValue, _, noValueResponse) = await ExecuteAsync(Result.Success.ToTypedHttpAccepted("/jobs/1"));
        Assert.Equal(202, noValue);
        Assert.Equal("/jobs/1", noValueResponse.Headers.Location.ToString());

        var (problem, _, _) = await ExecuteAsync(Fail<OrderDto>(new ConflictError()).ToTypedHttpAccepted(o => "/x"));
        Assert.Equal(409, problem);
    }

    [Fact]
    public async Task ToTypedHttpResult_with_your_own_typed_response()
    {
        var (redirect, _, response) = await ExecuteAsync(
            Ok(new OrderDto(7, "Book")).ToTypedHttpResult(o => TypedResults.Redirect($"/orders/{o.Id}")));
        Assert.Equal(302, redirect);
        Assert.Equal("/orders/7", response.Headers.Location.ToString());

        var (noValue, _, _) = await ExecuteAsync(Result.Success.ToTypedHttpResult(() => TypedResults.Accepted("/jobs/1")));
        Assert.Equal(202, noValue);

        bool called = false;
        var (problem, _, _) = await ExecuteAsync(
            Fail<OrderDto>(new NotFoundError("Order", 7)).ToTypedHttpResult(o => { called = true; return TypedResults.Ok(); }));
        Assert.Equal(404, problem);
        Assert.False(called);
    }

    [Fact]
    public async Task The_new_typed_forms_work_on_an_async_chain()
    {
        var (accepted, _, _) = await ExecuteAsync(await Task.FromResult(Ok(1)).ToTypedHttpAccepted());
        var (acceptedAt, _, _) = await ExecuteAsync(await Task.FromResult(Ok(1)).ToTypedHttpAccepted(x => $"/jobs/{x}"));
        var (noValue, _, _) = await ExecuteAsync(await Task.FromResult(Result.Success).ToTypedHttpAccepted());
        var (own, _, _) = await ExecuteAsync(await Task.FromResult(Ok(1)).ToTypedHttpResult(x => TypedResults.Redirect("/")));
        var (ownNoValue, _, _) = await ExecuteAsync(await Task.FromResult(Result.Success).ToTypedHttpResult(() => TypedResults.Redirect("/")));

        Assert.Equal((202, 202, 202, 302, 302), (accepted, acceptedAt, noValue, own, ownNoValue));
    }

    [Fact]
    public void OpenAPI_sees_the_type_your_own_response_returns_and_the_problems()
    {
        var accepted = Responses(() => Ok(new OrderDto(1, "Pen")).ToTypedHttpAccepted(o => $"/jobs/{o.Id}"));
        Assert.Equal(typeof(OrderDto), Assert.Single(accepted, r => r.StatusCode == 202).Type);

        var own = Responses(() => Ok(new OrderDto(1, "Pen")).ToTypedHttpResult(o => TypedResults.Accepted($"/jobs/{o.Id}", o)));
        Assert.Equal(typeof(OrderDto), Assert.Single(own, r => r.StatusCode == 202).Type);
        Assert.Contains(own, r => r.StatusCode == 404);
    }

    [Fact]
    public void A_file_declares_no_success_response_until_the_endpoint_adds_Produces()
    {
        Delegate export = () => Ok(1).ToTypedHttpResult(x => TypedResults.File(new byte[1], "text/csv"));
        Assert.DoesNotContain(Responses(export), r => r.StatusCode < 400);

        var app = WebApplication.CreateSlimBuilder().Build();
        app.MapGet("/export", export).Produces(200, contentType: "text/csv");
        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints));
        var responses = endpoint.Metadata.OfType<IProducesResponseTypeMetadata>().ToList();

        Assert.Contains("text/csv", Assert.Single(responses, r => r.StatusCode == 200).ContentTypes);
        Assert.Contains(responses, r => r.StatusCode == 404);
    }

    [Fact]
    public void ToTypedHttpCreated_does_not_build_the_location_on_an_error()
    {
        bool called = false;
        Fail<OrderDto>(new ConflictError()).ToTypedHttpCreated(o => { called = true; return "/x"; });
        Assert.False(called);
    }

    [Fact]
    public void An_endpoint_declares_the_success_and_every_standard_problem_status_for_OpenAPI()
    {
        var responses = Responses(() => Ok(new OrderDto(1, "Pen")).ToTypedHttpResult());

        var success = Assert.Single(responses, r => r.StatusCode == 200);
        Assert.Equal(typeof(OrderDto), success.Type);

        var problems = responses.Where(r => r.StatusCode >= 400).ToList();
        Assert.Equal(new[] { 400, 401, 403, 404, 409, 422, 429, 500, 503, 504 }, problems.Select(r => r.StatusCode));
        Assert.All(problems, r => Assert.Contains("application/problem+json", r.ContentTypes));
        Assert.Equal(typeof(HttpValidationProblemDetails), problems.Single(r => r.StatusCode == 400).Type);
        Assert.Equal(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), problems.Single(r => r.StatusCode == 404).Type);
    }

    [Fact]
    public void An_endpoint_also_declares_your_own_status_mappings()
    {
        var responses = Responses(
            () => Ok(1).ToTypedHttpResult(),
            services => services.AddResultProblems(o => o.Map<PaymentDeclinedError>(402)));

        Assert.Contains(responses, r => r.StatusCode == 402);
    }

    [Fact]
    public void An_async_endpoint_declares_201_or_204_for_OpenAPI()
    {
        var created = Responses(() => Task.FromResult(Ok(new OrderDto(1, "Pen"))).ToTypedHttpCreated(o => $"/orders/{o.Id}"));
        Assert.Equal(typeof(OrderDto), Assert.Single(created, r => r.StatusCode == 201).Type);

        var noContent = Responses(() => Task.FromResult(Result.Success).ToTypedHttpResult());
        Assert.Single(noContent, r => r.StatusCode == 204);
    }
}
