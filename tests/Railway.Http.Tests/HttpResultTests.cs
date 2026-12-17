using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Serialization;
using Railway.Http;

namespace Railway.Http.Tests;

public sealed record class Order(int Id, string Item);

[JsonSerializable(typeof(Order))]
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
internal sealed partial class TestJson : JsonSerializerContext;

public class HttpResultTests
{
    private static HttpResponseMessage Response(HttpStatusCode status, string? json = null, string mediaType = "application/problem+json")
    {
        var response = new HttpResponseMessage(status)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://api.example/orders/7"),
        };
        if (json is not null)
            response.Content = new StringContent(json, Encoding.UTF8, mediaType);
        return response;
    }

    private static T ErrorOf<T>(Result<Order> result) where T : Error =>
        Assert.IsType<T>(result.Value as Error ?? throw new Xunit.Sdk.XunitException("Expected an Error"));

    [Fact]
    public async Task A_success_gives_the_value_with_a_JsonTypeInfo()
    {
        var result = await Response(HttpStatusCode.OK, """{"id":7,"item":"Book"}""", "application/json")
            .ToResultAsync(TestJson.Default.Order);

        Assert.Equal(new Order(7, "Book"), Assert.IsType<Ok<Order>>(result.Value).Value);
    }

    [Fact]
    public async Task A_success_gives_the_value_with_reflection()
    {
        var result = await Response(HttpStatusCode.OK, """{"id":7,"item":"Book"}""", "application/json")
            .ToResultAsync<Order>();

        Assert.Equal(7, Assert.IsType<Ok<Order>>(result.Value).Value.Id);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, typeof(UnauthorizedError))]
    [InlineData(HttpStatusCode.Forbidden, typeof(ForbiddenError))]
    [InlineData(HttpStatusCode.NotFound, typeof(NotFoundError))]
    [InlineData(HttpStatusCode.RequestTimeout, typeof(TimeoutError))]
    [InlineData(HttpStatusCode.Conflict, typeof(ConflictError))]
    [InlineData(HttpStatusCode.UnprocessableEntity, typeof(BusinessRuleError))]
    [InlineData(HttpStatusCode.TooManyRequests, typeof(RateLimitedError))]
    [InlineData(HttpStatusCode.BadGateway, typeof(UnavailableError))]
    [InlineData(HttpStatusCode.ServiceUnavailable, typeof(UnavailableError))]
    [InlineData(HttpStatusCode.GatewayTimeout, typeof(TimeoutError))]
    [InlineData(HttpStatusCode.InternalServerError, typeof(UnexpectedError))]
    [InlineData(HttpStatusCode.BadRequest, typeof(ValidationError))]
    public async Task Each_status_gives_its_error(HttpStatusCode status, Type expected)
    {
        var result = await Response(status).ToResultAsync(TestJson.Default.Order);
        Assert.IsType(expected, result.Value);
    }

    [Fact]
    public async Task The_message_comes_from_the_title_then_the_detail()
    {
        var withTitle = await Response(HttpStatusCode.Conflict, """{"title":"Order changed","detail":"ignored"}""")
            .ToResultAsync(TestJson.Default.Order);
        Assert.Equal("Order changed", ErrorOf<ConflictError>(withTitle).Message);

        var withDetail = await Response(HttpStatusCode.Conflict, """{"detail":"Order changed"}""")
            .ToResultAsync(TestJson.Default.Order);
        Assert.Equal("Order changed", ErrorOf<ConflictError>(withDetail).Message);
    }

    [Fact]
    public async Task A_404_names_the_requested_path()
    {
        var result = await Response(HttpStatusCode.NotFound).ToResultAsync(TestJson.Default.Order);
        var error = ErrorOf<NotFoundError>(result);
        Assert.Equal("/orders/7", error.Resource);
        Assert.Equal("/orders/7 was not found", error.Message);
    }

    [Fact]
    public async Task RetryAfter_is_read_as_seconds_or_as_a_date()
    {
        var seconds = Response(HttpStatusCode.TooManyRequests);
        seconds.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(12));
        var rateLimited = ErrorOf<RateLimitedError>(await seconds.ToResultAsync(TestJson.Default.Order));
        Assert.Equal(TimeSpan.FromSeconds(12), rateLimited.RetryAfter);

        var date = Response(HttpStatusCode.ServiceUnavailable);
        date.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddMinutes(2));
        var unavailable = ErrorOf<UnavailableError>(await date.ToResultAsync(TestJson.Default.Order));
        Assert.InRange(unavailable.RetryAfter!.Value, TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(121));
    }

    [Fact]
    public async Task Another_status_keeps_the_bodys_code()
    {
        var withCode = await Response(HttpStatusCode.PaymentRequired, """{"title":"Card expired","code":"payment.declined"}""")
            .ToResultAsync(TestJson.Default.Order);
        var error = Assert.IsType<Error>(withCode.Value);
        Assert.Equal(("payment.declined", "Card expired"), (error.Code, error.Message));

        var withoutBody = await Response((HttpStatusCode)418).ToResultAsync(TestJson.Default.Order);
        Assert.Equal("http_418", Assert.IsType<Error>(withoutBody.Value).Code);
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_ignored()
    {
        var result = await Response(HttpStatusCode.Conflict, "<html>busy</html>", "text/html")
            .ToResultAsync(TestJson.Default.Order);
        Assert.Equal("The resource was changed by someone else", ErrorOf<ConflictError>(result).Message);

        var broken = await Response(HttpStatusCode.Conflict, "{not json").ToResultAsync(TestJson.Default.Order);
        Assert.IsType<ConflictError>(broken.Value);
    }

    [Fact]
    public async Task An_empty_or_invalid_success_body_is_an_UnexpectedError()
    {
        var empty = await Response(HttpStatusCode.OK, "null", "application/json").ToResultAsync(TestJson.Default.Order);
        Assert.Equal("The response body is empty or null", ErrorOf<UnexpectedError>(empty).Message);

        var invalid = await Response(HttpStatusCode.OK, "{oops", "application/json").ToResultAsync(TestJson.Default.Order);
        Assert.NotNull(ErrorOf<UnexpectedError>(invalid).Exception);
    }

    [Fact]
    public async Task A_result_without_a_value_ignores_the_success_body()
    {
        var ok = await Response(HttpStatusCode.NoContent).ToResultAsync();
        Assert.IsType<Ok>(ok.Value);

        var failed = await Response(HttpStatusCode.Forbidden).ToResultAsync();
        Assert.IsType<ForbiddenError>(failed.Value);
    }

    [Theory]
    [InlineData("int", "42", 42)]
    [InlineData("long", "9000000000", 9000000000L)]
    [InlineData("string", "007", "007")]
    [InlineData("int", "abc", "abc")]
    [InlineData("long", "1.5", "1.5")]
    [InlineData("guid", "not-a-guid", "not-a-guid")]
    [InlineData("decimal", "1.5", "1.5")]
    [InlineData(null, "42", "42")]
    public async Task A_404_reads_the_id_in_its_idType_and_keeps_anything_else_as_a_string(string? idType, string id, object expected)
    {
        string type = idType is null ? "" : ",\"idType\":\"" + idType + "\"";
        var result = await Response(HttpStatusCode.NotFound, $$"""{"title":"Not here","resource":"Order","id":"{{id}}"{{type}}}""")
            .ToResultAsync(TestJson.Default.Order);

        var error = ErrorOf<NotFoundError>(result);
        Assert.Equal("Order", error.Resource);
        Assert.Equal(expected, error.Id);
        Assert.Equal("Not here", error.Message);
    }

    [Fact]
    public async Task A_404_reads_a_guid_id()
    {
        var id = Guid.NewGuid();
        var result = await Response(HttpStatusCode.NotFound, $$"""{"resource":"Order","id":"{{id}}","idType":"guid"}""")
            .ToResultAsync(TestJson.Default.Order);

        Assert.Equal(id, ErrorOf<NotFoundError>(result).Id);
    }

    [Fact]
    public async Task An_aggregate_with_an_unknown_code_keeps_it_as_a_plain_error()
    {
        var result = await Response(HttpStatusCode.BadRequest, """{"errors":[{"code":"quota","message":"Quota exceeded"},{"code":"conflict"}]}""")
            .ToResultAsync(TestJson.Default.Order);

        var errors = ErrorOf<AggregateError>(result).Errors;
        Assert.Equal(typeof(Error), errors[0].GetType());
        Assert.Equal(("quota", "Quota exceeded"), (errors[0].Code, errors[0].Message));
        Assert.IsType<ConflictError>(errors[1]);
    }
}
