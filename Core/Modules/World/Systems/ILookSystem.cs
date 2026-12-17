using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.World.Systems
{
    /// <summary>What <c>look &lt;target&gt;</c> shows: the entity's name and authored description.</summary>
    public sealed record LookReadout(string Name, string Description);

    /// <summary>
    /// Finds and describes what <c>look &lt;target&gt;</c> names. One ordinal sequence counts
    /// straight through every place a player can look: players → mobs → room items (the room
    /// view's order) → the observer's inventory → their worn equipment.
    /// </summary>
    public interface ILookSystem
    {
        bool TryFindTarget(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint entityId);

        /// <summary>The entity's displayed name and description (empty when it has none, e.g. a player).</summary>
        LookReadout Describe(uint entityId);
    }
}
