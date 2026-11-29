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
    public void TraverseAll_processes_every_item_and_collects_every_error()
    {
        int calls = 0;
        var result = new[] { -1, 2, -3 }.TraverseAll(x =>
        {
            calls++;
            return x > 0 ? R.Ok(x) : R.Fail<int>(new ValidationError($"x{-x}", "Negative"));
        });

        var error = Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal(new[] { "x1", "x3" }, error.Fields.Keys.Order());
        Assert.Equal(3, calls);
    }

    [Fact]
    public void TraverseAll_gives_every_value_when_all_succeed()
    {
        var result = new[] { "a", "bb" }.TraverseAll(s => R.Ok(s.Length));
        Assert.Equal(new[] { 1, 2 }, R.Value(result));
    }

    [Fact]
    public void TraverseAll_mixed_errors_become_an_AggregateError()
    {
        var result = new[] { 1, 2 }.TraverseAll(x =>
            x == 1 ? R.Fail<int>(new ConflictError()) : R.Fail<int>(new NotFoundError("Item", x)));

        var error = Assert.IsType<AggregateError>(R.Error(result));
        Assert.Equal(2, error.Errors.Count);
    }

    [Fact]
    public async Task TraverseAllAsync_awaits_every_item_and_collects_every_error()
    {
        var order = new List<int>();
        var result = await new[] { 1, -2, 3, -4 }.TraverseAllAsync(async x =>
        {
            await Task.Yield();
            order.Add(x);
            return x > 0 ? R.Ok(x) : R.Fail<int>(new ValidationError($"x{-x}", "Negative"));
        });

        var error = Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal(2, error.Fields.Count);
        Assert.Equal(new[] { 1, -2, 3, -4 }, order);

        var allOk = await new[] { 1, 2 }.TraverseAllAsync(x => Task.FromResult(R.Ok(x * 10)));
        Assert.Equal(new[] { 10, 20 }, R.Value(allOk));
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
