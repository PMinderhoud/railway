using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Railway.AspNetCore.Tests;

public class ProducesErrorTests
{
    private static readonly Delegate Untyped = () => new Result<int>(new Ok<int>(1)).ToHttpResult();

    private static readonly Delegate Typed = () => new Result<int>(new Ok<int>(1)).ToTypedHttpResult();

    private static List<IProducesResponseTypeMetadata> Responses(Action<WebApplication> map, Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        configure?.Invoke(builder.Services);
        var app = builder.Build();
        map(app);
        var endpoint = Assert.Single(((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints));
        return endpoint.Metadata.OfType<IProducesResponseTypeMetadata>().ToList();
    }

    private static IEnumerable<int> Problems(IEnumerable<IProducesResponseTypeMetadata> responses) =>
        responses.Select(r => r.StatusCode).Where(s => s >= 400);

    [Fact]
    public void Only_the_named_errors_and_500_remain()
    {
        var responses = Responses(app => app.MapGet("/x", Typed).ProducesError<NotFoundError>().ProducesError<ConflictError>());

        Assert.Equal(new[] { 404, 409, 500 }, Problems(responses));
        Assert.Single(responses, r => r.StatusCode == 200);
        Assert.All(responses.Where(r => r.StatusCode >= 400), r => Assert.Equal(new[] { "application/problem+json" }, r.ContentTypes));
    }

    [Fact]
    public void Without_it_every_status_is_declared()
    {
        Assert.Equal(10, Problems(Responses(app => app.MapGet("/x", Typed))).Count());
    }

    [Fact]
    public void It_declares_the_errors_of_an_untyped_result_too()
    {
        Assert.Equal(new[] { 404, 500 }, Problems(Responses(app => app.MapGet("/x", Untyped).ProducesError<NotFoundError>())));
    }

    [Fact]
    public void The_status_comes_from_your_own_mapping_or_from_the_parent_error()
    {
        var own = Responses(app => app.MapGet("/x", Typed).ProducesError<PaymentDeclinedError>(),
            s => s.AddResultProblems(o => o.Map<PaymentDeclinedError>(402)));
        Assert.Equal(new[] { 402, 500 }, Problems(own));

        var inherited = Responses(app => app.MapGet("/x", Typed).ProducesError<PaymentDeclinedError>());
        Assert.Equal(new[] { 422, 500 }, Problems(inherited));
    }

    [Fact]
    public void A_validation_error_gives_a_validation_problem_and_an_aggregate_error_does_not()
    {
        var validation = Responses(app => app.MapGet("/x", Typed).ProducesError<ValidationError>());
        Assert.Equal(typeof(HttpValidationProblemDetails), validation.Single(r => r.StatusCode == 400).Type);

        var aggregate = Responses(app => app.MapGet("/x", Typed).ProducesError<AggregateError>());
        Assert.Equal(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), aggregate.Single(r => r.StatusCode == 400).Type);
    }

    [Fact]
    public void A_group_adds_its_errors_to_those_of_the_endpoint()
    {
        var responses = Responses(app =>
        {
            var group = app.MapGroup("/orders").ProducesError<UnauthorizedError>();
            group.MapGet("/x", Typed).ProducesError<NotFoundError>();
        });

        Assert.Equal(new[] { 401, 404, 500 }, Problems(responses));
    }

    [Fact]
    public void A_group_also_narrows_an_endpoint_that_names_nothing()
    {
        Assert.Equal(new[] { 401, 500 }, Problems(Responses(app =>
            app.MapGroup("/orders").ProducesError<UnauthorizedError>().MapGet("/x", Typed))));
    }

    [Fact]
    public void A_status_you_declared_yourself_is_kept()
    {
        var responses = Responses(app => app.MapGet("/x", Typed)
            .ProducesError<NotFoundError>().Produces<string>(404).ProducesProblem(418));

        Assert.Equal(typeof(string), Assert.Single(responses, r => r.StatusCode == 404).Type);
        Assert.Equal(new[] { 404, 418, 500 }, Problems(responses).Order());
    }

    [Fact]
    public async Task ApiExplorer_which_OpenAPI_reads_shows_the_narrowed_list()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddEndpointsApiExplorer();
        await using var app = builder.Build();
        app.MapGet("/x", Typed).ProducesError<NotFoundError>();

        // ApiExplorer only sees the endpoints of an app that runs; port 0 picks a free one.
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();

        var group = Assert.Single(app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items);
        Assert.Equal(new[] { 200, 404, 500 }, Assert.Single(group.Items).SupportedResponseTypes.Select(r => r.StatusCode).Order());
    }
}
