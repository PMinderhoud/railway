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
    /// <summary>Creates the error with code <c>not_found</c>.</summary>
    /// <param name="resource">What was looked for, such as <c>"Order"</c>.</param>
    /// <param name="id">The key it was looked for with.</param>
    /// <param name="message">The message for the user; by default "<paramref name="resource"/> <paramref name="id"/> was not found".</param>
    public NotFoundError(string resource, object id, string? message = null)
        : base("not_found", message ?? $"{resource} {id} was not found")
    {
        Resource = resource;
        Id = id;
    }

    /// <summary>What was looked for, such as <c>"Order"</c>.</summary>
    public string Resource { get; }

    /// <summary>The key it was looked for with.</summary>
    public object Id { get; }
}

/// <summary>The input itself is invalid, which can be seen from the request alone.</summary>
public record class ValidationError : Error
{
    /// <summary>Creates the error with code <c>validation</c>, for several fields at once.</summary>
    /// <param name="fields">Field name to the messages for that field.</param>
    /// <param name="message">The message for the user; by default "One or more fields are invalid".</param>
    public ValidationError(IReadOnlyDictionary<string, string[]> fields, string? message = null)
        : base("validation", message ?? "One or more fields are invalid")
    {
        Fields = fields;
    }

    /// <summary>Creates the error with code <c>validation</c>, for one field.</summary>
    /// <param name="field">The field's name, as the client knows it, such as <c>"email"</c>.</param>
    /// <param name="fieldMessage">What is wrong with the field.</param>
    /// <param name="message">The message for the user; by default "One or more fields are invalid".</param>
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
    /// <summary>Creates the error with code <c>conflict</c>.</summary>
    /// <param name="message">The message for the user; by default "The resource was changed by someone else".</param>
    public ConflictError(string? message = null)
        : base("conflict", message ?? "The resource was changed by someone else")
    {
    }
}

/// <summary>The user is not signed in, or the sign-in has expired.</summary>
public record class UnauthorizedError : Error
{
    /// <summary>Creates the error with code <c>unauthorized</c>.</summary>
    /// <param name="message">The message for the user; by default "You need to sign in first".</param>
    public UnauthorizedError(string? message = null)
        : base("unauthorized", message ?? "You need to sign in first")
    {
    }
}

/// <summary>The user is signed in but not allowed to do this.</summary>
public record class ForbiddenError : Error
{
    /// <summary>Creates the error with code <c>forbidden</c>.</summary>
    /// <param name="message">The message for the user; by default "You are not allowed to do this".</param>
    public ForbiddenError(string? message = null)
        : base("forbidden", message ?? "You are not allowed to do this")
    {
    }
}

/// <summary>The input is valid, but the current state of the system forbids the action.</summary>
public record class BusinessRuleError : Error
{
    /// <summary>Creates the error with code <c>business_rule</c>.</summary>
    /// <param name="rule">A fixed name for the rule, such as <c>order.already_shipped</c>.</param>
    /// <param name="message">The message for the user; by default "Rule <paramref name="rule"/> was not met".</param>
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
    /// <summary>Creates the error with code <c>timeout</c>.</summary>
    /// <param name="message">The message for the user; by default "The operation took too long".</param>
    public TimeoutError(string? message = null)
        : base("timeout", message ?? "The operation took too long")
    {
    }

    /// <summary>Always true: trying again later may be fast enough.</summary>
    public override bool IsTransient => true;
}

/// <summary>A dependency is down or overloaded for now. Transient.</summary>
public record class UnavailableError : Error
{
    /// <summary>Creates the error with code <c>unavailable</c>.</summary>
    /// <param name="retryAfter">How long to wait before trying again, when the dependency said so; it becomes the Retry-After header.</param>
    /// <param name="message">The message for the user; by default "The service is temporarily unavailable".</param>
    public UnavailableError(TimeSpan? retryAfter = null, string? message = null)
        : base("unavailable", message ?? "The service is temporarily unavailable")
    {
        RetryAfter = retryAfter;
    }

    /// <summary>How long to wait before trying again, or null when unknown. <c>Result.RetryAsync</c> waits this long.</summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>Always true: the dependency may be back later.</summary>
    public override bool IsTransient => true;
}

/// <summary>Too many requests were sent. Transient.</summary>
public record class RateLimitedError : Error
{
    /// <summary>Creates the error with code <c>rate_limited</c>.</summary>
    /// <param name="retryAfter">How long to wait before trying again; it becomes the Retry-After header.</param>
    /// <param name="message">The message for the user; by default "Too many requests, try again later".</param>
    public RateLimitedError(TimeSpan? retryAfter = null, string? message = null)
        : base("rate_limited", message ?? "Too many requests, try again later")
    {
        RetryAfter = retryAfter;
    }

    /// <summary>How long to wait before trying again, or null when unknown. <c>Result.RetryAsync</c> waits this long.</summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>Always true: the limit resets after a while.</summary>
    public override bool IsTransient => true;
}

/// <summary>
/// Something broke that nobody planned for. Use it at the boundary when you catch an exception.
/// The exception is for logging only and is never shown to users.
/// </summary>
public record class UnexpectedError : Error
{
    /// <summary>Creates the error with code <c>unexpected</c>.</summary>
    /// <param name="exception">The exception that caused it, for logging; never shown to users.</param>
    /// <param name="message">A message for logs; by default "Something went wrong". An HTTP response never shows it.</param>
    public UnexpectedError(Exception? exception = null, string? message = null)
        : base("unexpected", message ?? "Something went wrong")
    {
        Exception = exception;
    }

    /// <summary>The exception that caused the error, if any: for logging, never for users.</summary>
    public Exception? Exception { get; }
}

/// <summary>Several errors collected by <c>CombineAll</c> or <c>SequenceAll</c>.</summary>
public record class AggregateError : Error
{
    /// <summary>Creates the error with code <c>multiple</c>; its message joins the messages of <paramref name="errors"/>.</summary>
    /// <param name="errors">The collected errors, in the order they were found.</param>
    public AggregateError(IReadOnlyList<Error> errors)
        : base("multiple", string.Join("; ", errors.Select(e => e.Message)))
    {
        Errors = errors;
    }

    /// <summary>The collected errors, in the order they were found.</summary>
    public IReadOnlyList<Error> Errors { get; }

    /// <summary>True only when every collected error is transient, so a retry may fix all of them.</summary>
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
