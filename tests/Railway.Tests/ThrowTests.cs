namespace Railway.Tests;

public class ThrowTests
{
    private static readonly Error Boom = new("boom", "It broke");

    [Fact]
    public void ValueOrThrow_gives_the_value_on_the_green_track()
    {
        Assert.Equal(5, R.Ok(5).ValueOrThrow());
    }

    [Fact]
    public void ValueOrThrow_throws_a_ResultException_that_keeps_the_error()
    {
        var ex = Assert.Throws<ResultException>(() => R.Fail<int>(Boom).ValueOrThrow());
        Assert.Same(Boom, ex.Error);
        Assert.Null(ex.Reason);
        Assert.Equal("The result holds an error. boom: It broke", ex.Message);
    }

    [Fact]
    public void ValueOrThrow_puts_the_reason_first_in_the_message()
    {
        var ex = Assert.Throws<ResultException>(() => R.Fail<int>(Boom).ValueOrThrow("The seed data always has a user"));
        Assert.Equal("The seed data always has a user", ex.Reason);
        Assert.Equal("The seed data always has a user (boom: It broke)", ex.Message);
    }

    [Fact]
    public void An_unexpected_error_becomes_the_inner_exception()
    {
        var cause = new IOException("disk full");
        var ex = Assert.Throws<ResultException>(() => R.Fail<int>(new UnexpectedError(cause)).ValueOrThrow());
        Assert.Same(cause, ex.InnerException);
    }

    [Fact]
    public void ValueOr_with_a_throw_gives_your_own_exception()
    {
        Assert.Throws<InvalidOperationException>(() =>
            R.Fail<int>(Boom).ValueOr(e => throw new InvalidOperationException(e.Code)));
    }

    [Fact]
    public async Task ValueOrThrow_on_an_async_chain()
    {
        Assert.Equal(3, await Task.FromResult(R.Ok(3)).ValueOrThrow());
        var ex = await Assert.ThrowsAsync<ResultException>(() => Task.FromResult(R.Fail<int>(Boom)).ValueOrThrow("why"));
        Assert.Same(Boom, ex.Error);
    }

    [Fact]
    public void ThrowIfError_does_nothing_on_success()
    {
        Result.Success.ThrowIfError();
    }

    [Fact]
    public void ThrowIfError_throws_with_the_error_and_reason()
    {
        var error = new ConflictError("Already migrated");
        var ex = Assert.Throws<ResultException>(() => R.Fail(error).ThrowIfError("Migrations must run"));
        Assert.Same(error, ex.Error);
        Assert.Equal("Migrations must run (conflict: Already migrated)", ex.Message);
    }

    [Fact]
    public async Task ThrowIfError_on_an_async_chain()
    {
        await Task.FromResult(Result.Success).ThrowIfError();
        await Assert.ThrowsAsync<ResultException>(() => Task.FromResult(R.Fail(Boom)).ThrowIfError());
    }

    [Fact]
    public void An_empty_result_throws_the_empty_message_not_a_ResultException()
    {
        Assert.Throws<InvalidOperationException>(() => default(Result<int>).ValueOrThrow());
        Assert.Throws<InvalidOperationException>(() => default(Result).ThrowIfError());
    }
}
