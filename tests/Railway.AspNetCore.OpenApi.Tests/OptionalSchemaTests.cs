using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Railway.AspNetCore.OpenApi;

namespace Railway.AspNetCore.OpenApi.Tests;

public sealed record class Address(string Street);

/// <summary>Each Optional next to the plain property it should be described like.</summary>
public sealed record class ContactPatch(
    Optional<string?> Nickname, string? PlainNickname,
    Optional<string> Alias, string PlainAlias,
    Optional<int?> Age, int? PlainAge,
    Optional<int> Visits, int PlainVisits,
    Optional<Address> Home, Address PlainHome);

public class OptionalSchemaTests
{
    /// <summary>The OpenAPI document of an app with a PATCH endpoint, as a client would download it.</summary>
    private static async Task<JsonElement> DocumentAsync(bool addOptionalSupport)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddOpenApi(options =>
        {
            if (addOptionalSupport)
                options.AddOptionalSupport();
        });
        await using var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.MapOpenApi();
        app.MapPatch("/contacts", (ContactPatch patch) => "ok");
        await app.StartAsync();

        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        using var document = JsonDocument.Parse(await http.GetStringAsync("/openapi/v1.json"));
        return document.RootElement.Clone();
    }

    private static JsonElement Patch(JsonElement document) =>
        document.GetProperty("components").GetProperty("schemas").GetProperty("ContactPatch");

    [Theory]
    [InlineData("nickname")]
    [InlineData("alias")]
    [InlineData("age")]
    [InlineData("visits")]
    [InlineData("home")]
    public async Task An_Optional_is_described_exactly_like_the_plain_property(string name)
    {
        var properties = Patch(await DocumentAsync(addOptionalSupport: true)).GetProperty("properties");
        var plain = "plain" + char.ToUpperInvariant(name[0]) + name[1..];

        Assert.Equal(JsonSerializer.Serialize(properties.GetProperty(plain)), JsonSerializer.Serialize(properties.GetProperty(name)));
    }

    [Fact]
    public async Task Nullability_follows_the_declaration()
    {
        var properties = Patch(await DocumentAsync(addOptionalSupport: true)).GetProperty("properties");
        static bool AllowsNull(JsonElement p) => p.GetProperty("type") is { ValueKind: JsonValueKind.Array } types
            && types.EnumerateArray().Any(t => t.GetString() == "null");

        Assert.True(AllowsNull(properties.GetProperty("nickname")));
        Assert.False(AllowsNull(properties.GetProperty("alias")));
        Assert.True(AllowsNull(properties.GetProperty("age")));
        Assert.False(AllowsNull(properties.GetProperty("visits")));
    }

    [Fact]
    public async Task Optional_properties_are_not_required_and_plain_ones_still_are()
    {
        var required = Patch(await DocumentAsync(addOptionalSupport: true)).GetProperty("required")
            .EnumerateArray().Select(r => r.GetString()!).Order().ToArray();

        Assert.Equal(new[] { "plainAge", "plainAlias", "plainHome", "plainNickname", "plainVisits" }, required);
    }

    [Fact]
    public async Task No_Optional_component_is_left_in_the_document()
    {
        var schemas = (await DocumentAsync(addOptionalSupport: true)).GetProperty("components").GetProperty("schemas");
        Assert.DoesNotContain(schemas.EnumerateObject(), s => s.Name.StartsWith("Optional", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_it_Optionals_are_required_and_have_no_type()
    {
        var patch = Patch(await DocumentAsync(addOptionalSupport: false));
        Assert.Contains("nickname", patch.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal("#/components/schemas/OptionalOfstring", patch.GetProperty("properties").GetProperty("nickname").GetProperty("$ref").GetString());
    }
}
