using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using Railway.Http;

namespace Railway.Http.Tests;

public sealed record class ContactChanges(Optional<string?> Nickname, Optional<int?> Age);

// A source-generated context does not look inside an Optional, so the value types are listed themselves.
[JsonSerializable(typeof(ContactChanges))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int?))]
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
internal sealed partial class ChangesJson : JsonSerializerContext;

/// <summary>Railway.Http reads an Optional the PATCH way without any setup: the converter comes with the type.</summary>
public class OptionalResponseTests
{
    private static HttpResponseMessage Ok(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static string Case<T>(Optional<T> optional) => optional switch
    {
        Set<T>(var value) => $"Set({value?.ToString() ?? "null"})",
        Unset => "Unset",
    };

    private static string Describe(Result<ContactChanges> result) =>
        result.Match(c => $"{Case(c.Nickname)} {Case(c.Age)}", error => error.Code);

    [Fact]
    public async Task With_a_JsonTypeInfo_each_case_comes_back()
    {
        Assert.Equal("Unset Unset", Describe(await Ok("{}").ToResultAsync(ChangesJson.Default.ContactChanges)));
        Assert.Equal("Set(null) Set(36)", Describe(await Ok("""{"nickname":null,"age":36}""").ToResultAsync(ChangesJson.Default.ContactChanges)));
    }

    [Fact]
    public async Task With_reflection_each_case_comes_back()
    {
        Assert.Equal("Unset Set(null)", Describe(await Ok("""{"age":null}""").ToResultAsync<ContactChanges>()));
        Assert.Equal("Set(Ada) Unset", Describe(await Ok("""{"nickname":"Ada"}""").ToResultAsync<ContactChanges>()));
    }
}
