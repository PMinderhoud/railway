using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Railway.AspNetCore.Tests;

public sealed record class NicknamePatch(Optional<string?> Nickname, Optional<int?> Age);

public class OptionalJsonEndpointTests
{
    private static string Case<T>(Optional<T> optional) => optional switch
    {
        Set<T>(var value) => $"Set({value?.ToString() ?? "null"})",
        Unset => "Unset",
    };

    /// <summary>Runs a small app on a free port with a PATCH endpoint that echoes what it read, and a GET that returns an Unset.</summary>
    private static async Task<(WebApplication App, HttpClient Http)> StartAsync(bool addOptionalJson)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        if (addOptionalJson)
            builder.Services.AddOptionalJson();
        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.MapPatch("/contacts", (NicknamePatch patch) => $"{Case(patch.Nickname)} {Case(patch.Age)}");
        app.MapGet("/contacts", () => new NicknamePatch("Ada", default));
        await app.StartAsync();
        return (app, new HttpClient { BaseAddress = new Uri(app.Urls.First()) });
    }

    private static Task<HttpResponseMessage> PatchAsync(HttpClient http, string json) =>
        http.PatchAsync("/contacts", new StringContent(json, Encoding.UTF8, "application/json"));

    [Fact]
    public async Task A_request_body_reads_each_case_also_without_AddOptionalJson()
    {
        var (app, http) = await StartAsync(addOptionalJson: false);
        await using var _ = app;
        using var __ = http;

        Assert.Equal("Unset Unset", await (await PatchAsync(http, "{}")).Content.ReadAsStringAsync());
        Assert.Equal("Set(null) Unset", await (await PatchAsync(http, """{"nickname":null}""")).Content.ReadAsStringAsync());
        Assert.Equal("Set(Ada) Set(36)", await (await PatchAsync(http, """{"nickname":"Ada","age":36}""")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task With_AddOptionalJson_a_response_leaves_Unset_out()
    {
        var (app, http) = await StartAsync(addOptionalJson: true);
        await using var _ = app;
        using var __ = http;

        Assert.Equal("""{"nickname":"Ada"}""", await http.GetStringAsync("/contacts"));
    }

    [Fact]
    public async Task Without_AddOptionalJson_a_response_with_Unset_fails_instead_of_sending_null()
    {
        var (app, http) = await StartAsync(addOptionalJson: false);
        await using var _ = app;
        using var __ = http;

        using var response = await http.GetAsync("/contacts");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public void AddOptionalJson_also_sets_up_MVC_controllers()
    {
        var services = new ServiceCollection().AddOptionalJson();
        services.AddControllers();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value.JsonSerializerOptions;

        Assert.Equal("""{"nickname":"Ada"}""", System.Text.Json.JsonSerializer.Serialize(new NicknamePatch("Ada", default), options));
    }
}
