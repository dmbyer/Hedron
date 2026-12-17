namespace Hedron.Core.Output
{
    /// <summary>
    /// One line of a stacked listing (room view, <c>inventory</c>, shop <c>list</c>): the displayed
    /// name and how many identical instances the line stands for. <see cref="Count"/> ≥ 2 renders
    /// on telnet as a leading <c>(xN)</c>; the agent view carries <c>count</c> (INV-32). Ordinals
    /// count instances, so a <c>(x3)</c> line takes three.
    /// </summary>
    public sealed record ListingRow(string Name, int Count = 1)
    {
        /// <summary>
        /// The one <c>(xN) </c> stack prefix every listing renders (output-standards stack rule), or
        /// empty for a single instance. Static, so it never reaches the agent JSON.
        /// </summary>
        public static string StackPrefix(int count) => count >= 2 ? $"(x{count}) " : string.Empty;
    }
}
