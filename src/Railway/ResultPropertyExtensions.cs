namespace Railway;

/// <summary>
/// Track checks as properties, for the few places where a chain or a <c>switch</c> reads worse,
/// such as a guard in a loop. Prefer <c>Match</c> or a <c>switch</c> to get at the value or error.
/// </summary>
public static class ResultPropertyExtensions
{
    extension<T>(Result<T> result)
    {
        /// <summary>True when the result is on the green track.</summary>
        public bool IsOk => result.Value is Ok<T>;

        /// <summary>True when the result is on the red track.</summary>
        public bool IsError => result.Value is Error;
    }

    extension(Result result)
    {
        /// <summary>True when the result is on the green track.</summary>
        public bool IsOk => result.Value is Ok;

        /// <summary>True when the result is on the red track.</summary>
        public bool IsError => result.Value is Error;
    }
}
