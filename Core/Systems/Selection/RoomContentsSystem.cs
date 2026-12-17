using System.Collections.Generic;
using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;

namespace Hedron.Core.Systems.Selection
{
    /// <inheritdoc cref="IRoomContentsSystem"/>
    public sealed class RoomContentsSystem : IRoomContentsSystem
    {
        private readonly EntityService _entities;
        private readonly IPerceptionSystem _perception;

        public RoomContentsSystem(EntityService entities, IPerceptionSystem perception)
        {
            _entities = entities;
            _perception = perception;
        }

        public IReadOnlyList<StackRow<uint>> GetItems(uint observerEntityId, uint roomEntityId) =>
            Stacked(InRoom<ItemDataComponent>(observerEntityId, roomEntityId));

        public IReadOnlyList<StackRow<uint>> GetPlayers(uint observerEntityId, uint roomEntityId) =>
            EntityStacker.Stack(
                InRoom<PlayerComponent>(observerEntityId, roomEntityId).Where(id => id != observerEntityId),
                _ => null);

        public IReadOnlyList<StackRow<uint>> GetMobs(uint observerEntityId, uint roomEntityId) =>
            Stacked(InRoom<MobDataComponent>(observerEntityId, roomEntityId));

        public bool TryFindItem(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint itemEntityId) =>
            Select(GetItems(observerEntityId, roomEntityId), spec, out itemEntityId);

        public bool TryFindPlayer(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint playerEntityId) =>
            Select(GetPlayers(observerEntityId, roomEntityId), spec, out playerEntityId);

        public bool TryFindMob(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint mobEntityId) =>
            Select(GetMobs(observerEntityId, roomEntityId), spec, out mobEntityId);

        private IEnumerable<uint> InRoom<TIdentity>(uint observerEntityId, uint roomEntityId)
            where TIdentity : class, IComponent
        {
            var ids = new List<uint>();
            foreach (var (entityId, _) in _entities.GetAllComponents<TIdentity>())
            {
                if (!_entities.TryGet<LocationComponent>(entityId, out var location) ||
                    location.RoomEntityId != roomEntityId)
                    continue;
                if (!_perception.CanPerceive(observerEntityId, entityId)) continue;
                ids.Add(entityId);
            }
            ids.Sort();
            return ids;
        }

        private IReadOnlyList<StackRow<uint>> Stacked(IEnumerable<uint> ordered) =>
            EntityStacker.Stack(ordered, id => StackKeys.Default(_entities, id));

        private bool Select(IReadOnlyList<StackRow<uint>> rows, TargetSpec spec, out uint entityId) =>
            OrdinalSelector.TrySelect(
                EntityStacker.Expand(rows), spec, id => EntityMatchText.Of(_entities, id), out entityId);
    }
}
