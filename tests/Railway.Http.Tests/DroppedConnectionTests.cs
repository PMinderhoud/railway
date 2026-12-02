using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Railway.Http.Tests;

/// <summary>A real server that promises a body and closes the connection halfway through it.</summary>
public sealed class DroppedConnectionTests : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly HttpClient _http = new();

    public DroppedConnectionTests() => _listener.Start();

    public void Dispose()
    {
        _http.Dispose();
        _listener.Dispose();
    }

    private Uri Serve(string status, string contentType, string partOfBody)
    {
        _ = Task.Run(async () =>
        {
            using var client = await _listener.AcceptTcpClientAsync();
            var stream = client.GetStream();
            _ = await stream.ReadAsync(new byte[4096]);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: 1000\r\n\r\n{partOfBody}"));
        });
        return new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/orders/7");
    }

    [Theory]
    [InlineData(HttpCompletionOption.ResponseContentRead)]
    [InlineData(HttpCompletionOption.ResponseHeadersRead)]
    public async Task A_connection_that_drops_in_the_body_becomes_an_UnavailableError(HttpCompletionOption completion)
    {
        var uri = Serve("200 OK", "application/json", """{"id":7,""");

        var result = await _http.GetAsync(uri, completion).ToResultAsync(TestJson.Default.Order);

        Assert.IsType<UnavailableError>(result.Value);
    }

    [Fact]
    public async Task The_same_goes_for_the_reflection_overload()
    {
        var uri = Serve("200 OK", "application/json", """{"id":7,""");

        var result = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ToResultAsync<Order>();

        Assert.IsType<UnavailableError>(result.Value);
    }

    [Fact]
    public async Task An_error_response_keeps_its_status_when_its_body_drops()
    {
        var uri = Serve("409 Conflict", "application/problem+json", """{"title":"Order""");

        var result = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ToResultAsync();

        Assert.IsType<ConflictError>(result.Value);
    }
}
