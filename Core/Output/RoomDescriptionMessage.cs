using System.Collections.Generic;
using Hedron.Core;

namespace Hedron.Core.Output
{
    /// <summary>
    /// Full room description: name, body text, exit map, the other players present, and the mobs
    /// and items the viewer perceives — stacked rows in the room view's order (characters before
    /// items; output-standards D6), the same order <c>N.keyword</c> counts.
    /// </summary>
    public sealed record RoomDescriptionMessage(
        [property: System.Text.Json.Serialization.JsonIgnore] uint RoomEntityId,
        string Name,
        string Description,
        IReadOnlyDictionary<Direction, string> Exits,
        IReadOnlyList<string> OccupantNames,
        IReadOnlyList<ListingRow> Items,
        IReadOnlyList<ListingRow> Mobs) : IOutputMessage
    {
        public OutputCategory Category => OutputCategory.Info;
    }
}
