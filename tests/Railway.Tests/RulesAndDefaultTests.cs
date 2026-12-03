namespace Railway.Tests;

public class RulesAndDefaultTests
{
    private sealed record class Order(int Id);

    private static readonly Result NotBlocked = Result.Success;

    private static readonly Result Blocked = new BusinessRuleError("customer.blocked");

    [Fact]
    public void ValueOrDefault_gives_the_value_or_null_for_a_class()
    {
        Order? found = R.Ok(new Order(1)).ValueOrDefault();
        Order? missing = R.Fail<Order>(new NotFoundError("Order", 1)).ValueOrDefault();

        Assert.Equal(new Order(1), found);
        Assert.Null(missing);
    }

    [Fact]
    public void ValueOrDefault_gives_the_default_of_a_value_type()
    {
        Assert.Equal(0, R.Fail<int>(new ConflictError()).ValueOrDefault());
        Assert.Null(R.Fail<int?>(new ConflictError()).ValueOrDefault());
    }

    [Fact]
    public async Task ValueOrDefault_on_an_async_chain()
    {
        Assert.Equal(new Order(2), await Task.FromResult(R.Ok(new Order(2))).ValueOrDefault());
        Assert.Null(await Task.FromResult(R.Fail<Order>(new TimeoutError())).ValueOrDefault());
    }

    [Fact]
    public void CombineAll_collects_the_errors_of_values_and_rules_together()
    {
        var result = Result.CombineAll(
            R.Fail<string>(new ValidationError("name", "Required")),
            R.Ok(30),
            Blocked,
            R.Fail(new ValidationError("email", "Taken")));

        var error = Assert.IsType<AggregateError>(R.Error(result));
        Assert.Equal(new[] { "validation", "business_rule", "validation" }, error.Errors.Select(e => e.Code));
    }

    [Fact]
    public void Validation_errors_from_values_and_rules_merge_into_one()
    {
        var result = Result.CombineAll(
            R.Fail<string>(new ValidationError("name", "Required")),
            R.Ok(30),
            R.Fail(new ValidationError("email", "Taken")));

        var error = Assert.IsType<ValidationError>(R.Error(result));
        Assert.Equal(new[] { "email", "name" }, error.Fields.Keys.Order());
    }

    [Fact]
    public void CombineAll_gives_the_values_when_every_rule_holds()
    {
        Result<(string, int)> both = Result.CombineAll(R.Ok("Ada"), R.Ok(30), NotBlocked, NotBlocked);
        Assert.Equal(("Ada", 30), R.Value(both));

        Result<string> one = Result.CombineAll(R.Ok("Ada"), NotBlocked);
        Assert.Equal("Ada", R.Value(one));

        var seven = Result.CombineAll(R.Ok(1), R.Ok(2), R.Ok(3), R.Ok(4), R.Ok(5), R.Ok(6), R.Ok(7), NotBlocked);
        Assert.Equal((1, 2, 3, 4, 5, 6, 7), R.Value(seven));
    }

    [Fact]
    public void A_single_failing_rule_fails_the_whole()
    {
        var result = Result.CombineAll(R.Ok("Ada"), R.Ok(30), NotBlocked, Blocked);
        Assert.IsType<BusinessRuleError>(R.Error(result));
    }

    [Fact]
    public void CombineAll_of_rules_only()
    {
        Assert.IsType<Ok>(Result.CombineAll(NotBlocked, NotBlocked).Value);
        Assert.IsType<Ok>(Result.CombineAll().Value);

        var failed = Result.CombineAll(Blocked, R.Fail(new ConflictError()));
        Assert.Equal(2, Assert.IsType<AggregateError>(R.Error(failed)).Errors.Count);
    }

    [Fact]
    public void The_forms_without_rules_still_resolve_as_before()
    {
        Result<(string, int)> pair = Result.CombineAll(R.Ok("Ada"), R.Ok(30));
        Assert.Equal(("Ada", 30), R.Value(pair));

        var withoutRules = Result.CombineAll(R.Ok("Ada"));
        Assert.Equal("Ada", R.Value(withoutRules));
    }

    [Fact]
    public void An_empty_rule_throws_like_an_empty_value()
    {
        Assert.Throws<InvalidOperationException>(() => Result.CombineAll(R.Ok(1), default(Result)));
    }
}
