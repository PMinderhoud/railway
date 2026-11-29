namespace Railway.Tests;

public class ConversionTests
{
    private static Result<string> Required(string? value, string field) =>
        string.IsNullOrWhiteSpace(value)
            ? new Result<string>(new ValidationError(field, $"{field} is required"))
            : value.Trim();

    private static Result<int> Parse(string text)
    {
        if (!int.TryParse(text, out var number))
            return new ValidationError("number", "Not a number");
        if (number < 0)
            return new BusinessRuleError("number.negative");
        return number;
    }

    [Fact]
    public void A_plain_value_goes_to_the_green_track()
    {
        Result<int> result = 5;
        Assert.Equal(5, R.Value(result));
    }

    [Fact]
    public void A_plain_value_works_in_a_ternary()
    {
        Assert.Equal("Ada", R.Value(Required("  Ada ", "name")));
        Assert.IsType<ValidationError>(R.Error(Required(" ", "name")));
    }

    [Fact]
    public void Returning_a_value_or_an_error_picks_the_track()
    {
        Assert.Equal(42, R.Value(Parse("42")));
        Assert.IsType<ValidationError>(R.Error(Parse("x")));
        Assert.IsType<BusinessRuleError>(R.Error(Parse("-1")));
    }

    [Fact]
    public void An_error_typed_as_Error_goes_to_the_red_track()
    {
        Error error = new ConflictError();
        Result<int> result = error;
        Assert.Same(error, R.Error(result));
    }

    [Fact]
    public void An_Ok_goes_to_the_green_track()
    {
        Result<int> result = new Ok<int>(7);
        Assert.Equal(7, R.Value(result));
    }

    // Documents the edge case: in a Result<Error>, the implicit conversion from T wins over the
    // union's own conversion, so an Error becomes the value on the green track. Avoid Result<Error>.
    [Fact]
    public void In_a_result_of_Error_an_error_becomes_the_value()
    {
        Result<Error> result = new ConflictError();
        var ok = Assert.IsType<Ok<Error>>(result.Value);
        Assert.IsType<ConflictError>(ok.Value);
    }
}
