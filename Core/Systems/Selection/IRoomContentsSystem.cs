using System.Collections.Generic;

namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// The observer-scoped, ordered, stacked view of what is in a room — read by the room
    /// listing (<c>BroadcastSystem</c>) and by every finder that targets a room entity, so the two
    /// never disagree. Core tier because core <c>BroadcastSystem</c> reads it (INV-2). Order is
    /// entity id ascending; a stack sits at its first member. Players never stack and the players
    /// view leaves out the observer.
    /// </summary>
    public interface IRoomContentsSystem
    {
        IReadOnlyList<StackRow<uint>> GetItems(uint observerEntityId, uint roomEntityId);
        IReadOnlyList<StackRow<uint>> GetPlayers(uint observerEntityId, uint roomEntityId);
        IReadOnlyList<StackRow<uint>> GetMobs(uint observerEntityId, uint roomEntityId);

        bool TryFindItem(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint itemEntityId);
        bool TryFindPlayer(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint playerEntityId);
        bool TryFindMob(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint mobEntityId);
    }
}
