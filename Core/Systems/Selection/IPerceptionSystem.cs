namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// The single choke point for "can this observer perceive that entity?". Every ordered view
    /// filters through it, so an entity the observer cannot perceive is missing from both the
    /// listing and the ordinal sequence. Perception must be lasting state (has noticed X), never a
    /// roll per view — otherwise the line a player read and the entity <c>2.rat</c> hits could
    /// differ. Future stealth/darkness/invisibility enter as contributors pulled on read.
    /// </summary>
    public interface IPerceptionSystem
    {
        bool CanPerceive(uint observerEntityId, uint entityId);
    }

    /// <summary>No perception rules exist yet: everything is perceived.</summary>
    public sealed class PerceptionSystem : IPerceptionSystem
    {
        public bool CanPerceive(uint observerEntityId, uint entityId) => true;
    }
}
