using System;
using System.Collections.Generic;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.Items.Systems
{
    public sealed class EquipmentSystem : IEquipmentSystem
    {
        private readonly EntityService _entityService;

        private readonly IPerceptionSystem _perception;

        public EquipmentSystem(EntityService entityService, IPerceptionSystem perception)
        {
            _entityService = entityService;
            _perception = perception;
        }

        public IReadOnlyList<uint> GetEquippedInOrder(uint observerEntityId, uint characterEntityId)
        {
            if (!_entityService.TryGet<EquipmentComponent>(characterEntityId, out var eq))
                return Array.Empty<uint>();

            var ordered = new List<uint>();
            foreach (var slot in Enum.GetValues<WornSlot>())
            {
                if (!eq.Slots.TryGetValue(slot, out var id) || ordered.Contains(id)) continue;
                if (!_perception.CanPerceive(observerEntityId, id)) continue;
                ordered.Add(id);
            }
            return ordered;
        }

        public bool TryFindEquippedItem(uint observerEntityId, uint characterEntityId, TargetSpec spec, out uint itemEntityId) =>
            OrdinalSelector.TrySelect(
                GetEquippedInOrder(observerEntityId, characterEntityId),
                spec,
                id => EntityMatchText.Of(_entityService, id),
                out itemEntityId);

        public IReadOnlyList<WornSlot> GetWornSlots(uint itemEntityId)
        {
            if (_entityService.TryGet<ItemDataComponent>(itemEntityId, out var data) &&
                data.WornSlots is { Count: > 0 })
                return data.WornSlots;
            return Array.Empty<WornSlot>();
        }

        public IReadOnlyList<uint> GetEquippedItems(uint characterEntityId)
        {
            if (!_entityService.TryGet<EquipmentComponent>(characterEntityId, out var eq))
                return Array.Empty<uint>();
            return new List<uint>(eq.Slots.Values);
        }

        public void EquipItem(uint characterEntityId, uint itemEntityId)
        {
            var slots = GetWornSlots(itemEntityId);
            if (slots.Count == 0) return;

            // Implicitly remove any item already in the target slots.
            foreach (var slot in slots)
                RemoveFromSlot(characterEntityId, slot);

            // Move out of inventory.
            if (_entityService.TryGet<InventoryComponent>(characterEntityId, out var inv))
                inv.ItemEntityIds.Remove(itemEntityId);

            // Place in all declared slots.
            if (_entityService.TryGet<EquipmentComponent>(characterEntityId, out var eq))
            {
                foreach (var slot in slots)
                    eq.Slots[slot] = itemEntityId;
            }
        }

        public void RemoveItem(uint characterEntityId, uint itemEntityId)
        {
            if (!_entityService.TryGet<EquipmentComponent>(characterEntityId, out var eq))
                return;

            var slotsToRemove = new List<WornSlot>();
            foreach (var (slot, id) in eq.Slots)
            {
                if (id == itemEntityId)
                    slotsToRemove.Add(slot);
            }
            foreach (var slot in slotsToRemove)
                eq.Slots.Remove(slot);

            if (_entityService.TryGet<InventoryComponent>(characterEntityId, out var inv))
                inv.ItemEntityIds.Add(itemEntityId);
        }

        public void RemoveFromSlot(uint characterEntityId, WornSlot slot)
        {
            if (!_entityService.TryGet<EquipmentComponent>(characterEntityId, out var eq))
                return;
            if (!eq.Slots.TryGetValue(slot, out var existingId))
                return;

            eq.Slots.Remove(slot);

            // If the displaced item doesn't occupy any other slot, move it back to inventory.
            if (!eq.Slots.ContainsValue(existingId))
            {
                if (_entityService.TryGet<InventoryComponent>(characterEntityId, out var inv))
                    inv.ItemEntityIds.Add(existingId);
            }
        }
    }
}
