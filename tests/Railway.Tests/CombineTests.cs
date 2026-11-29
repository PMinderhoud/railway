namespace Railway.Tests;

public class CombineTests
{
    [Fact]
    public void Static_Combine_joins_independent_results_into_a_tuple()
    {
        var result = Result.Combine(R.Ok("Ada"), R.Ok(36), R.Ok(true));
        Assert.Equal(("Ada", 36, true), R.Value(result));
    }

    [Fact]
    public void Static_Combine_returns_the_first_error()
    {
        var first = new ValidationError("name", "Required");
        var second = new ValidationError("age", "Too low");
        var result = Result.Combine(R.Fail<string>(first), R.Fail<int>(second));
        Assert.Same(first, R.Error(result));
    }

    [Fact]
    public void CombineAll_merges_validation_errors_into_one()
    {
        var result = Result.CombineAll(
            R.Fail<string>(new ValidationError("name", "Required")),
            R.Fail<int>(new ValidationError("age", "Too low")),
            R.Ok(true));

        var error = Assert.IsType<ValidationError>(R.Error(result));
        Assert.True(error.Fields.ContainsKey("name"));
        Assert.True(error.Fields.ContainsKey("age"));
    }

    [Fact]
    public void CombineAll_aggregates_mixed_errors()
    {
        var result = Result.CombineAll(
            R.Fail<string>(new NotFoundError("User", 1)),
            R.Fail<int>(new ValidationError("age", "Too low")));

        var error = Assert.IsType<AggregateError>(R.Error(result));
        Assert.Equal(2, error.Errors.Count);
    }

    [Fact]
    public void Combine_extension_keeps_the_chain_flat_and_unpacks_the_tuple()
    {
        var result = R.Ok("Ada")
            .Combine(name => R.Ok(name.Length))
            .Combine((name, length) => R.Ok(length * 2))
            .Ensure((name, length, doubled) => doubled == 6, new BusinessRuleError("length"))
            .Map((name, length, doubled) => $"{name}:{length}:{doubled}");

        Assert.Equal("Ada:3:6", R.Value(result));
    }

    [Fact]
    public void Ensure_unpacks_the_tuple_for_the_error_factory()
    {
        var result = R.Ok("Ada")
            .Combine(name => R.Ok(name.Length))
            .Ensure((name, length) => length > 5, (name, length) => new ValidationError("name", $"{name} has {length} letters"));

        var error = Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal("Ada has 3 letters", error.Fields["name"][0]);
    }

    [Fact]
    public void Switch_unpacks_the_tuple()
    {
        string seen = "";
        R.Ok("Ada")
            .Combine(name => R.Ok(name.Length))
            .Switch((name, length) => seen = $"{name}:{length}", e => seen = e.Code);

        Assert.Equal("Ada:3", seen);
    }

    [Fact]
    public void Tuple_overloads_work_up_to_seven_values()
    {
        var result = R.Ok(1)
            .Combine(a => R.Ok(2))
            .Combine((a, b) => R.Ok(3))
            .Combine((a, b, c) => R.Ok(4))
            .Combine((a, b, c, d) => R.Ok(5))
            .Combine((a, b, c, d, e) => R.Ok(6))
            .Combine((a, b, c, d, e, f) => R.Ok(7))
            .Map((a, b, c, d, e, f, g) => a + b + c + d + e + f + g);

        Assert.Equal(28, R.Value(result));
    }

    [Fact]
    public void Combine_extension_stops_at_the_first_error()
    {
        bool called = false;
        var result = R.Ok(1)
            .Combine(_ => R.Fail<int>(new ConflictError()))
            .Combine((a, b) => { called = true; return R.Ok(3); });

        Assert.IsType<ConflictError>(R.Error(result));
        Assert.False(called);
    }
}
