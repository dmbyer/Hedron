using System.Collections.Generic;
using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.World.Systems
{
    /// <inheritdoc cref="ILookSystem"/>
    public sealed class LookSystem : ILookSystem
    {
        private readonly EntityService _entities;
        private readonly IRoomContentsSystem _roomContents;
        private readonly IItemSystem _items;
        private readonly IEquipmentSystem _equipment;

        public LookSystem(
            EntityService entities,
            IRoomContentsSystem roomContents,
            IItemSystem items,
            IEquipmentSystem equipment)
        {
            _entities = entities;
            _roomContents = roomContents;
            _items = items;
            _equipment = equipment;
        }

        public bool TryFindTarget(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint entityId) =>
            OrdinalSelector.TrySelect(
                Sequence(observerEntityId, roomEntityId),
                spec,
                id => EntityMatchText.Of(_entities, id),
                out entityId);

        public LookReadout Describe(uint entityId)
        {
            if (_entities.TryGet<ItemDataComponent>(entityId, out var item))
                return new LookReadout(item.Name, item.Description);
            if (_entities.TryGet<MobDataComponent>(entityId, out var mob))
                return new LookReadout(mob.Name, mob.Description);
            return new LookReadout(EntityMatchText.NameOf(_entities, entityId), string.Empty);
        }

        private IEnumerable<uint> Sequence(uint observerEntityId, uint roomEntityId) =>
            EntityStacker.Expand(_roomContents.GetPlayers(observerEntityId, roomEntityId))
                .Concat(EntityStacker.Expand(_roomContents.GetMobs(observerEntityId, roomEntityId)))
                .Concat(EntityStacker.Expand(_roomContents.GetItems(observerEntityId, roomEntityId)))
                .Concat(EntityStacker.Expand(_items.GetInventoryRows(observerEntityId, observerEntityId)))
                .Concat(_equipment.GetEquippedInOrder(observerEntityId, observerEntityId));
    }
}
