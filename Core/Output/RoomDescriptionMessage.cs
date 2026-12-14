using System.Collections.Generic;
using Hedron.Core;

namespace Hedron.Core.Output
{
    /// <summary>Full room description: name, body text, exit map, visible occupants, and items on the ground.</summary>
    public sealed record RoomDescriptionMessage(
        [property: System.Text.Json.Serialization.JsonIgnore] uint RoomEntityId,
        string Name,
        string Description,
        IReadOnlyDictionary<Direction, string> Exits,
        IReadOnlyList<string> OccupantNames,
        IReadOnlyList<string> Items,
        IReadOnlyList<string> Mobs) : IOutputMessage
    {
        public OutputCategory Category => OutputCategory.Info;
    }
}
