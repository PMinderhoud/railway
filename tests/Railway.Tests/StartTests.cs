namespace Railway.Tests;

public class StartTests
{
    private sealed class User(string name)
    {
        public string Name { get; } = name;
    }

    [Fact]
    public void ToResult_wraps_a_value()
    {
        Assert.Equal("x", R.Value("x".ToResult()));
    }

    [Fact]
    public void ToResult_with_an_error_handles_null_references()
    {
        User? missing = null;
        var notFound = new NotFoundError("User", 7);
        Assert.Same(notFound, R.Error(missing.ToResult(notFound)));
        Assert.Equal("Ada", R.Value(new User("Ada").ToResult(notFound)).Name);
    }

    [Fact]
    public void ToResult_with_an_error_handles_nullable_value_types()
    {
        int? missing = null;
        int? present = 3;
        var error = new NotFoundError("Count", 0);
        Assert.Same(error, R.Error(missing.ToResult(error)));
        Assert.Equal(3, R.Value(present.ToResult(error)));
    }

    [Fact]
    public async Task ToResult_on_an_async_lookup()
    {
        var error = new NotFoundError("User", 1);
        var result = await Task.FromResult<User?>(null).ToResult(error);
        Assert.Same(error, R.Error(result));
    }

    [Fact]
    public void ToResult_on_a_result_returns_it_as_is()
    {
        var ok = new Ok<int>(5);
        Result<int> result = new(ok);
        Assert.Same(ok, result.ToResult().Value);
    }

    [Fact]
    public void Try_turns_an_exception_into_an_UnexpectedError()
    {
        var result = Result.Try<int>(() => throw new FormatException("bad"));
        var error = Assert.IsType<UnexpectedError>(R.Error(result));
        Assert.IsType<FormatException>(error.Exception);
    }

    [Fact]
    public void Try_uses_the_given_error_builder()
    {
        var result = Result.Try(() => int.Parse("x"), ex => new ValidationError("number", ex.Message));
        Assert.IsType<ValidationError>(R.Error(result));
    }

    [Fact]
    public void Try_never_catches_cancellation()
    {
        Assert.Throws<OperationCanceledException>(() =>
            Result.Try(() => throw new OperationCanceledException()));
    }

    [Fact]
    public async Task TryAsync_never_catches_cancellation()
    {
        await Assert.ThrowsAsync<TaskCanceledException>(() =>
            Result.TryAsync(() => Task.FromCanceled(new CancellationToken(true))));
    }

    [Fact]
    public void ToResult_without_an_error_keeps_null_reference_as_success()
    {
        string? missing = null;
        Result<string?> result = missing.ToResult();
        Assert.True(result.IsOk);
        Assert.Null(R.Value(result));
    }

    [Fact]
    public void ToResult_without_an_error_keeps_a_missing_value_type_as_success()
    {
        int? missing = null;
        Result<int?> result = missing.ToResult();
        Assert.True(result.IsOk);
        Assert.Null(R.Value(result));
    }

    [Fact]
    public async Task ToResult_without_an_error_on_an_async_lookup_keeps_null()
    {
        Result<User?> result = (await Task.FromResult<User?>(null)).ToResult();
        Assert.True(result.IsOk);
    }
}
