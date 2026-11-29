namespace Railway;

/// <summary>
/// Thrown by <c>ValueOrThrow</c> and <c>ThrowIfError</c> when a result is on the red track: the
/// place where failure was not expected, such as startup code or a test. Keeps the
/// <see cref="Railway.Error"/>, so a top-level handler can still read it.
/// </summary>
public sealed class ResultException : Exception
{
    /// <summary>Creates the exception for <paramref name="error"/>, with an optional reason why it was not expected.</summary>
    /// <param name="error">The error the result held.</param>
    /// <param name="reason">Why the result should not have failed; it leads the message.</param>
    public ResultException(Error error, string? reason = null)
        : base(BuildMessage(error, reason), (error as UnexpectedError)?.Exception)
    {
        Error = error;
        Reason = reason;
    }

    /// <summary>The error the result held.</summary>
    public Error Error { get; }

    /// <summary>Why the result should not have failed, when the caller gave one.</summary>
    public string? Reason { get; }

    private static string BuildMessage(Error error, string? reason)
    {
        ArgumentNullException.ThrowIfNull(error);
        string detail = $"{error.Code}: {error.Message}";
        return reason is null ? $"The result holds an error. {detail}" : $"{reason} ({detail})";
    }
}
