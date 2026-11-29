namespace Railway;

/// <summary>
/// An expected failure on the red track. Derive from it, or from one of the standard errors,
/// to model your own errors.
/// </summary>
/// <param name="Code">A stable, machine-readable code, for logs and API clients.</param>
/// <param name="Message">A message for the user.</param>
public record class Error(string Code, string Message)
{
    /// <summary>True when retrying the same operation later may succeed.</summary>
    public virtual bool IsTransient => false;
}

/// <summary>The requested resource does not exist.</summary>
public record class NotFoundError : Error
{
    public NotFoundError(string resource, object id, string? message = null)
        : base("not_found", message ?? $"{resource} {id} was not found")
    {
        Resource = resource;
        Id = id;
    }

    public string Resource { get; }

    public object Id { get; }
}

/// <summary>The input itself is invalid, which can be seen from the request alone.</summary>
public record class ValidationError : Error
{
    public ValidationError(IReadOnlyDictionary<string, string[]> fields, string? message = null)
        : base("validation", message ?? "One or more fields are invalid")
    {
        Fields = fields;
    }

    public ValidationError(string field, string fieldMessage, string? message = null)
        : this(new Dictionary<string, string[]> { [field] = [fieldMessage] }, message)
    {
    }

    /// <summary>Field name to the messages for that field.</summary>
    public IReadOnlyDictionary<string, string[]> Fields { get; }
}

/// <summary>Two changes collide; retrying with fresh data may succeed.</summary>
public record class ConflictError : Error
{
    public ConflictError(string? message = null)
        : base("conflict", message ?? "The resource was changed by someone else")
    {
    }
}

/// <summary>The user is not signed in, or the sign-in has expired.</summary>
public record class UnauthorizedError : Error
{
    public UnauthorizedError(string? message = null)
        : base("unauthorized", message ?? "You need to sign in first")
    {
    }
}

/// <summary>The user is signed in but not allowed to do this.</summary>
public record class ForbiddenError : Error
{
    public ForbiddenError(string? message = null)
        : base("forbidden", message ?? "You are not allowed to do this")
    {
    }
}

/// <summary>The input is valid, but the current state of the system forbids the action.</summary>
public record class BusinessRuleError : Error
{
    public BusinessRuleError(string rule, string? message = null)
        : base("business_rule", message ?? $"Rule {rule} was not met")
    {
        Rule = rule;
    }

    /// <summary>A fixed name for the rule, such as <c>order.already_shipped</c>.</summary>
    public string Rule { get; }
}

/// <summary>An operation took longer than allowed. Transient.</summary>
public record class TimeoutError : Error
{
    public TimeoutError(string? message = null)
        : base("timeout", message ?? "The operation took too long")
    {
    }

    public override bool IsTransient => true;
}

/// <summary>A dependency is down or overloaded for now. Transient.</summary>
public record class UnavailableError : Error
{
    public UnavailableError(TimeSpan? retryAfter = null, string? message = null)
        : base("unavailable", message ?? "The service is temporarily unavailable")
    {
        RetryAfter = retryAfter;
    }

    public TimeSpan? RetryAfter { get; }

    public override bool IsTransient => true;
}

/// <summary>Too many requests were sent. Transient.</summary>
public record class RateLimitedError : Error
{
    public RateLimitedError(TimeSpan? retryAfter = null, string? message = null)
        : base("rate_limited", message ?? "Too many requests, try again later")
    {
        RetryAfter = retryAfter;
    }

    public TimeSpan? RetryAfter { get; }

    public override bool IsTransient => true;
}

/// <summary>
/// Something broke that nobody planned for. Use it at the boundary when you catch an exception.
/// The exception is for logging only and is never shown to users.
/// </summary>
public record class UnexpectedError : Error
{
    public UnexpectedError(Exception? exception = null, string? message = null)
        : base("unexpected", message ?? "Something went wrong")
    {
        Exception = exception;
    }

    public Exception? Exception { get; }
}

/// <summary>Several errors collected by <c>CombineAll</c> or <c>SequenceAll</c>.</summary>
public record class AggregateError : Error
{
    public AggregateError(IReadOnlyList<Error> errors)
        : base("multiple", string.Join("; ", errors.Select(e => e.Message)))
    {
        Errors = errors;
    }

    public IReadOnlyList<Error> Errors { get; }

    public override bool IsTransient => Errors.Count > 0 && Errors.All(e => e.IsTransient);
}

internal static class ErrorAggregation
{
    /// <summary>
    /// Turns collected errors into one: a single error as is, only validation errors merged into
    /// one <see cref="ValidationError"/>, anything else into an <see cref="AggregateError"/>.
    /// </summary>
    internal static Error Combine(IReadOnlyList<Error> errors)
    {
        if (errors.Count == 1)
            return errors[0];

        if (errors.All(e => e is ValidationError))
        {
            var fields = new Dictionary<string, string[]>();
            foreach (var error in errors.Cast<ValidationError>())
            {
                foreach (var (field, messages) in error.Fields)
                {
                    fields[field] = fields.TryGetValue(field, out var existing)
                        ? [.. existing, .. messages]
                        : messages;
                }
            }

            return new ValidationError(fields);
        }

        return new AggregateError(errors);
    }
}
