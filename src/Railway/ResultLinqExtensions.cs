namespace Railway;

/// <summary>
/// <c>Select</c> and <c>SelectMany</c> for query syntax: <c>from x in a from y in b select ...</c>.
/// Each <c>from</c> is a <c>Bind</c>. There is deliberately no <c>Where</c>: use <c>Ensure</c>.
/// </summary>
public static class ResultLinqExtensions
{
    extension<T>(Result<T> source)
    {
        /// <summary>Alias for <c>Map</c>.</summary>
        public Result<U> Select<U>(Func<T, U> selector) => source.Map(selector);

        /// <summary>Alias for <c>Bind</c>.</summary>
        public Result<U> SelectMany<U>(Func<T, Result<U>> selector) => source.Bind(selector);

        /// <summary>The overload query syntax uses for several <c>from</c> clauses.</summary>
        public Result<V> SelectMany<U, V>(Func<T, Result<U>> bind, Func<T, U, V> project)
        {
            ArgumentNullException.ThrowIfNull(bind);
            ArgumentNullException.ThrowIfNull(project);
            return source.Bind(t => bind(t).Map(u => project(t, u)));
        }
    }
}
