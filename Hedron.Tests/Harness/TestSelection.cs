using System.Collections.Generic;
using Hedron.Core.ECS;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Systems.Selection;

namespace Hedron.Tests.Harness
{
    /// <summary>
    /// Builds the ordinal-targeting selection substrate for hand-wired tests. Every view filters
    /// through an <see cref="IPerceptionSystem"/>; pass a <see cref="HidingPerception"/> to test
    /// that an unperceived entity is missing from listings and takes no ordinal.
    /// </summary>
    public static class TestSelection
    {
        public static IPerceptionSystem Perceive(IPerceptionSystem? perception) =>
            perception ?? new PerceptionSystem();

        public static RoomContentsSystem Rooms(EntityService ecs, IPerceptionSystem? perception = null) =>
            new(ecs, Perceive(perception));

        public static ItemSystem Items(EntityService ecs, IPerceptionSystem? perception = null) =>
            new(ecs, Rooms(ecs, perception), Perceive(perception));

        public static EquipmentSystem Equipment(EntityService ecs, IPerceptionSystem? perception = null) =>
            new(ecs, Perceive(perception));
    }

    /// <summary>A perception stub that hides the given entities from every observer.</summary>
    public sealed class HidingPerception : IPerceptionSystem
    {
        private readonly HashSet<uint> _hidden;

        public HidingPerception(params uint[] hidden) => _hidden = new HashSet<uint>(hidden);

        public void Hide(uint entityId) => _hidden.Add(entityId);

        public bool CanPerceive(uint observerEntityId, uint entityId) => !_hidden.Contains(entityId);
    }
}
