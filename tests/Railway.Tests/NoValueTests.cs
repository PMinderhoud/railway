namespace Railway.Tests;

public class NoValueTests
{
    [Fact]
    public void Success_matches_the_green_track()
    {
        Assert.Equal("done", Result.Success.Match(() => "done", e => e.Code));
    }

    [Fact]
    public void Map_goes_from_no_value_to_a_value()
    {
        var result = Result.Success.Map(() => 42);
        Assert.Equal(42, R.Value(result));
    }

    [Fact]
    public void Bind_from_a_value_to_no_value_and_back()
    {
        var result = R.Ok(5)
            .Bind(x => x > 0 ? Result.Success : R.Fail(new ConflictError()))
            .Bind(() => R.Ok("saved"));

        Assert.Equal("saved", R.Value(result));
    }

    [Fact]
    public void Ensure_on_a_result_without_a_value()
    {
        var error = new ForbiddenError();
        var result = Result.Success.Ensure(() => false, error);
        Assert.Same(error, R.Error(result));
    }

    [Fact]
    public void WithoutValue_keeps_success_or_failure()
    {
        Assert.Equal("ok", R.Ok(1).WithoutValue().Match(() => "ok", e => e.Code));
        Assert.Equal("conflict", R.Fail<int>(new ConflictError()).WithoutValue().Match(() => "ok", e => e.Code));
    }
}
