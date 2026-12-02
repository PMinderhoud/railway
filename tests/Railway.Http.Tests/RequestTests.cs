using System.Net;
using System.Text;
using Railway.Http;

namespace Railway.Http.Tests;

public class RequestTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public List<HttpResponseMessage> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await send(request, cancellationToken);
            response.RequestMessage = request;
            Sent.Add(response);
            return response;
        }
    }

    private sealed class TrackedContent(string json) : StringContent(json, Encoding.UTF8, "application/json")
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    [Fact]
    public async Task A_request_gives_the_value_and_disposes_the_response()
    {
        var content = new TrackedContent("""{"id":3,"item":"Pen"}""");
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content })))
        {
            BaseAddress = new Uri("https://api.example/"),
        };

        var result = await http.GetAsync("orders/3").ToResultAsync(TestJson.Default.Order);

        Assert.Equal(new Order(3, "Pen"), Assert.IsType<Ok<Order>>(result.Value).Value);
        Assert.True(content.Disposed);
    }

    [Fact]
    public async Task A_failed_connection_becomes_an_UnavailableError()
    {
        using var http = new HttpClient(new StubHandler((_, _) => throw new HttpRequestException("Connection refused")));

        var result = await http.GetAsync("https://api.example/orders/3").ToResultAsync(TestJson.Default.Order);

        var error = Assert.IsType<UnavailableError>(result.Value);
        Assert.True(error.IsTransient);
    }

    [Fact]
    public async Task An_HttpClient_timeout_becomes_a_TimeoutError()
    {
        using var http = new HttpClient(new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }))
        {
            Timeout = TimeSpan.FromMilliseconds(30),
        };

        var result = await http.GetAsync("https://api.example/orders/3").ToResultAsync();

        Assert.IsType<TimeoutError>(result.Value);
    }

    [Fact]
    public async Task Your_own_cancellation_keeps_propagating()
    {
        using var http = new HttpClient(new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            http.GetAsync("https://api.example/orders/3", cts.Token).ToResultAsync(TestJson.Default.Order, cts.Token));
    }

    [Fact]
    public async Task Together_with_RetryAsync_a_503_is_retried()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(++calls < 3
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":1,"item":"Cup"}""", Encoding.UTF8, "application/json") })));

        var result = await Result.RetryAsync(
            ct => http.GetAsync("https://api.example/orders/1", ct).ToResultAsync(TestJson.Default.Order, ct),
            new RetryOptions { BaseDelay = TimeSpan.Zero });

        Assert.Equal("Cup", Assert.IsType<Ok<Order>>(result.Value).Value.Item);
        Assert.Equal(3, calls);
    }
}
