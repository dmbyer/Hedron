using System.Collections.Generic;

namespace Hedron.Core.Output
{
    /// <summary>
    /// Lists the items carried by the player. Always non-empty — the command writes a
    /// plain "You are carrying nothing." when the inventory is empty and skips this message.
    /// Rows are stacked (same blueprint + name) in carried order — the order <c>N.keyword</c> counts.
    /// </summary>
    public sealed record InventoryListMessage(IReadOnlyList<ListingRow> Items) : IOutputMessage
    {
        public OutputCategory Category => OutputCategory.Info;
    }
}
