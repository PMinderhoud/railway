namespace Railway.Tests;

public class CollectionTests
{
    [Fact]
    public void Sequence_returns_all_values()
    {
        var result = new[] { R.Ok(1), R.Ok(2) }.Sequence();
        Assert.Equal(new[] { 1, 2 }, R.Value(result));
    }

    [Fact]
    public void Traverse_stops_processing_after_the_first_error()
    {
        int calls = 0;
        var result = new[] { 1, -1, 3 }.Traverse(x =>
        {
            calls++;
            return x > 0 ? R.Ok(x) : R.Fail<int>(new ValidationError("x", "Negative"));
        });

        Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void SequenceAll_collects_every_error()
    {
        var result = new[]
        {
            R.Fail<int>(new ValidationError("a", "Bad")),
            R.Ok(2),
            R.Fail<int>(new ValidationError("b", "Bad")),
        }.SequenceAll();

        var error = Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal(2, error.Fields.Count);
    }

    [Fact]
    public void Partition_keeps_both_sides()
    {
        var (ok, errors) = new[]
        {
            R.Ok(1),
            R.Fail<int>(new ConflictError()),
            R.Ok(3),
        }.Partition();

        Assert.Equal(new[] { 1, 3 }, ok);
        Assert.Single(errors);
    }

    [Fact]
    public void Sequence_for_results_without_a_value()
    {
        var conflict = new ConflictError();
        Assert.Same(conflict, R.Error(new[] { Result.Success, R.Fail(conflict) }.Sequence()));
    }
}
