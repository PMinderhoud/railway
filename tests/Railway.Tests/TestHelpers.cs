namespace Railway.Tests;

internal static class R
{
    public static Result<T> Ok<T>(T value) => new(new Ok<T>(value));

    public static Result<T> Fail<T>(Error error) => new(error);

    public static Result Fail(Error error) => new(error);

    public static T Value<T>(Result<T> result) => result.Value switch
    {
        Ok<T> ok => ok.Value,
        Error error => throw new Xunit.Sdk.XunitException($"Expected Ok but got {error.Code}: {error.Message}"),
        _ => throw new Xunit.Sdk.XunitException("Expected Ok but the result is empty"),
    };

    public static Error Error<T>(Result<T> result) => result.Value as Error
        ?? throw new Xunit.Sdk.XunitException("Expected an Error");

    public static Error Error(Result result) => result.Value as Error
        ?? throw new Xunit.Sdk.XunitException("Expected an Error");
}

public sealed record class PaymentDeclinedError(string Reason) : BusinessRuleError("payment.declined", Reason);
