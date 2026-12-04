using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Railway.Tests;

public sealed record class ContactPatch(Optional<string?> Nickname, Optional<int?> Age, Optional<int> Visits);

public sealed class Holder<T>
{
    public Optional<T> Value { get; set; }
}

// A source-generated context does not look inside an Optional, so the value types are listed themselves.
[JsonSerializable(typeof(ContactPatch))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(int))]
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
internal sealed partial class PatchJson : JsonSerializerContext;

// Lacks the value types on purpose, to test the runtime error that ROP005 warns about at compile time.
#pragma warning disable ROP005
[JsonSerializable(typeof(ContactPatch))]
internal sealed partial class ContextWithoutValueTypes : JsonSerializerContext;
#pragma warning restore ROP005

public class OptionalJsonTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    private static string Case<T>(Optional<T> optional) => optional switch
    {
        Set<T>(var value) => $"Set({value?.ToString() ?? "null"})",
        Unset => "Unset",
    };

    private static string Describe(ContactPatch patch) =>
        $"{Case(patch.Nickname)} {Case(patch.Age)} {Case(patch.Visits)}";

    [Fact]
    public void A_missing_property_is_Unset_null_is_Set_null_and_a_value_is_Set()
    {
        Assert.Equal("Unset Unset Unset", Describe(JsonSerializer.Deserialize<ContactPatch>("{}", Web)!));
        Assert.Equal("Set(null) Set(null) Unset", Describe(JsonSerializer.Deserialize<ContactPatch>("""{"nickname":null,"age":null}""", Web)!));
        Assert.Equal("Set(Ada) Set(36) Set(2)", Describe(JsonSerializer.Deserialize<ContactPatch>("""{"nickname":"Ada","age":36,"visits":2}""", Web)!));
    }

    [Fact]
    public void Null_for_a_value_that_cannot_be_null_is_refused()
    {
        var ex = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ContactPatch>("""{"visits":null}""", Web));
        Assert.Contains("Optional<Int32?>", ex.Message);
    }

    [Fact]
    public void WithOptionalSupport_leaves_Unset_out_and_writes_Set_null_as_null()
    {
        var options = new JsonSerializerOptions(Web).WithOptionalSupport();
        var patch = new ContactPatch(Nickname: null, Age: default, Visits: 3);

        Assert.Equal("""{"nickname":null,"visits":3}""", JsonSerializer.Serialize(patch, options));
    }

    [Fact]
    public void Without_WithOptionalSupport_writing_Unset_throws_instead_of_sending_null()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(new ContactPatch(default, 1, 2), Web));
        Assert.Contains("WithOptionalSupport()", ex.Message);
    }

    [Fact]
    public void A_source_generated_context_reads_Optional_without_reflection()
    {
        var patch = JsonSerializer.Deserialize("""{"nickname":null,"age":36}""", PatchJson.Default.ContactPatch)!;
        Assert.Equal("Set(null) Set(36) Unset", Describe(patch));
    }

    [Fact]
    public void A_source_generated_context_writes_with_WithOptionalSupport()
    {
        var options = new JsonSerializerOptions { TypeInfoResolver = PatchJson.Default }.WithOptionalSupport();
        var json = JsonSerializer.Serialize(new ContactPatch("Ada", default, default), options);

        Assert.Equal("""{"Nickname":"Ada"}""", json);
    }

    [Fact]
    public void Round_trip_keeps_each_case()
    {
        var options = new JsonSerializerOptions(Web).WithOptionalSupport();
        var patch = new ContactPatch(null, default, 5);

        var back = JsonSerializer.Deserialize<ContactPatch>(JsonSerializer.Serialize(patch, options), options)!;
        Assert.Equal("Set(null) Unset Set(5)", Describe(back));
    }

    [Fact]
    public void An_Optional_the_generator_cannot_see_must_be_registered_by_hand()
    {
        // Holder<T> uses an open Optional<T>, so the generator registers nothing for Holder<DateOnly>.
        var before = new JsonSerializerOptions(Web);
        var ex = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Deserialize<Holder<DateOnly>>("""{"Value":"2026-12-04"}""", before));
        Assert.Contains("OptionalJsonConverters.Register<DateOnly>()", ex.Message);

        OptionalJsonConverters.Register<DateOnly>();
        OptionalJsonConverters.Register<DateOnly>();   // a second time does nothing

        // System.Text.Json remembers a failed contract in the options and their resolver, so both are fresh, as at startup.
        var holder = JsonSerializer.Deserialize<Holder<DateOnly>>("""{"Value":"2026-12-04"}""", new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() })!;
        Assert.True(holder.Value.TryGetValue(out var date));
        Assert.Equal(new DateOnly(2026, 12, 4), date);
    }

    [Fact]
    public void A_context_that_does_not_list_the_value_type_says_which_to_add()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            JsonSerializer.Deserialize("""{"Nickname":"Ada"}""", ContextWithoutValueTypes.Default.ContactPatch));
        Assert.Contains("[JsonSerializable(typeof(String))]", ex.Message);
    }

    [Fact]
    public void WithOptionalSupport_needs_a_resolver()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new JsonSerializerOptions().WithOptionalSupport());
        Assert.Contains("TypeInfoResolver", ex.Message);
    }
}
