namespace Railway.Tests;

public class ErrorTests
{
    [Fact]
    public void Standard_errors_set_their_code_and_default_message()
    {
        var error = new NotFoundError("User", 42);
        Assert.Equal("not_found", error.Code);
        Assert.Equal("User 42 was not found", error.Message);
    }

    [Fact]
    public void The_default_message_can_be_overridden()
    {
        Assert.Equal("Nope", new ForbiddenError("Nope").Message);
    }

    [Fact]
    public void Only_temporary_errors_are_transient()
    {
        Assert.True(new TimeoutError().IsTransient);
        Assert.True(new UnavailableError(TimeSpan.FromSeconds(5)).IsTransient);
        Assert.True(new RateLimitedError().IsTransient);
        Assert.False(new ConflictError().IsTransient);
        Assert.False(new Error("custom", "Custom").IsTransient);
    }

    [Fact]
    public void Your_own_errors_can_derive_from_a_standard_error()
    {
        Error error = new PaymentDeclinedError("Card expired");
        var rule = Assert.IsAssignableFrom<BusinessRuleError>(error);
        Assert.Equal("business_rule", error.Code);
        Assert.Equal("payment.declined", rule.Rule);
        Assert.Equal("Card expired", error.Message);
    }

    [Fact]
    public void Errors_are_compared_by_value()
    {
        Assert.Equal(new ConflictError("x"), new ConflictError("x"));
    }
}
