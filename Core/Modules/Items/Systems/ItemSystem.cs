using System;
using System.Collections.Generic;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.Items.Systems
{
    public sealed class ItemSystem : IItemSystem
    {
        private readonly EntityService _entityService;
        private readonly IRoomContentsSystem _roomContents;
        private readonly IPerceptionSystem _perception;

        public ItemSystem(EntityService entityService, IRoomContentsSystem roomContents, IPerceptionSystem perception)
        {
            _entityService = entityService;
            _roomContents = roomContents;
            _perception = perception;
        }

        public bool TryFindItemInRoom(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint itemEntityId) =>
            _roomContents.TryFindItem(observerEntityId, roomEntityId, spec, out itemEntityId);

        public IReadOnlyList<StackRow<uint>> GetInventoryRows(uint observerEntityId, uint holderEntityId)
        {
            var perceived = new List<uint>();
            foreach (var id in GetItemsInInventory(holderEntityId))
                if (_perception.CanPerceive(observerEntityId, id))
                    perceived.Add(id);
            return EntityStacker.Stack(perceived, id => StackKeys.Default(_entityService, id));
        }

        public bool TryFindItemInInventory(uint observerEntityId, uint holderEntityId, TargetSpec spec, out uint itemEntityId) =>
            OrdinalSelector.TrySelect(
                EntityStacker.Expand(GetInventoryRows(observerEntityId, holderEntityId)),
                spec,
                id => EntityMatchText.Of(_entityService, id),
                out itemEntityId);

        public IReadOnlyList<uint> GetItemsInRoom(uint roomEntityId)
        {
            var result = new List<uint>();
            foreach (var (entityId, _) in _entityService.GetAllComponents<ItemDataComponent>())
            {
                if (_entityService.TryGet<LocationComponent>(entityId, out var loc) &&
                    loc.RoomEntityId == roomEntityId)
                    result.Add(entityId);
            }
            return result;
        }

        public IReadOnlyList<uint> GetItemsInInventory(uint holderEntityId)
        {
            if (!_entityService.TryGet<InventoryComponent>(holderEntityId, out var inv))
                return Array.Empty<uint>();
            return inv.ItemEntityIds.AsReadOnly();
        }

        public void MoveToInventory(uint itemEntityId, uint holderEntityId)
        {
            if (!_entityService.HasComponent<LocationComponent>(itemEntityId))
                return; // already picked up — race condition, silently no-op

            _entityService.RemoveComponent<LocationComponent>(itemEntityId);
            // INV-21: BlueprintComponent is preserved as an origin record on pickup.
            // Spawn-slot vacancy is tracked by SpawnSystem via domain events, not by
            // clearing BlueprintComponent on the live entity.

            if (_entityService.TryGet<InventoryComponent>(holderEntityId, out var inv))
                inv.ItemEntityIds.Add(itemEntityId);
        }

        public void DropToRoom(uint itemEntityId, uint holderEntityId, uint roomEntityId)
        {
            if (_entityService.TryGet<InventoryComponent>(holderEntityId, out var inv))
                inv.ItemEntityIds.Remove(itemEntityId);

            var blueprintId = _entityService.TryGet<BlueprintComponent>(roomEntityId, out var bp)
                ? bp.BlueprintId
                : null;
            _entityService.AddComponent(itemEntityId, new LocationComponent
            {
                RoomEntityId = roomEntityId,
                RoomBlueprintId = blueprintId,
            });
        }

        public void MoveBetweenInventories(uint itemEntityId, uint fromHolderEntityId, uint toHolderEntityId)
        {
            // Remove from source holder's inventory (silent no-op if not found — race condition).
            if (_entityService.TryGet<InventoryComponent>(fromHolderEntityId, out var fromInv))
                fromInv.ItemEntityIds.Remove(itemEntityId);

            // Append to destination holder's inventory.
            // INV-21: BlueprintComponent is NOT cleared — preserved as an origin record.
            // LocationComponent is NOT touched — this is inventory→inventory only.
            if (_entityService.TryGet<InventoryComponent>(toHolderEntityId, out var toInv))
                toInv.ItemEntityIds.Add(itemEntityId);
        }
    }
}
