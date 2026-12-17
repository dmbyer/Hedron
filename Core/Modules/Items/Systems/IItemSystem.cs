using System.Collections.Generic;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.Items.Systems
{
    /// <summary>
    /// Query and mutation operations on item entities. Pure ECS mutations only —
    /// no event publication, no persistence calls. Those are the command's responsibility.
    /// </summary>
    public interface IItemSystem
    {
        /// <summary>Returns entity ids of all items currently on the ground in <paramref name="roomEntityId"/>.</summary>
        IReadOnlyList<uint> GetItemsInRoom(uint roomEntityId);

        /// <summary>Returns entity ids of all items in <paramref name="holderEntityId"/>'s inventory.</summary>
        IReadOnlyList<uint> GetItemsInInventory(uint holderEntityId);

        /// <summary>
        /// Picks the item <paramref name="spec"/> names among the room items
        /// <paramref name="observerEntityId"/> perceives, counting the room view's expanded order
        /// (<see cref="IRoomContentsSystem.GetItems"/>). Returns <c>false</c> on a miss.
        /// </summary>
        bool TryFindItemInRoom(uint observerEntityId, uint roomEntityId, TargetSpec spec, out uint itemEntityId);

        /// <summary>
        /// The <c>inventory</c> listing: <paramref name="holderEntityId"/>'s carried items that
        /// <paramref name="observerEntityId"/> perceives, in list order, stacked by blueprint +
        /// displayed name. <see cref="TryFindItemInInventory(uint, uint, TargetSpec, out uint)"/>
        /// counts its expanded order.
        /// </summary>
        IReadOnlyList<StackRow<uint>> GetInventoryRows(uint observerEntityId, uint holderEntityId);

        /// <summary>
        /// Picks the carried item <paramref name="spec"/> names, counting the expanded order of
        /// <see cref="GetInventoryRows"/>. Returns <c>false</c> on a miss.
        /// </summary>
        bool TryFindItemInInventory(uint observerEntityId, uint holderEntityId, TargetSpec spec, out uint itemEntityId);



        /// <summary>
        /// Moves <paramref name="itemEntityId"/> from the ground into <paramref name="holderEntityId"/>'s
        /// inventory: removes <c>LocationComponent</c> from the item and appends to
        /// <c>InventoryComponent.ItemEntityIds</c>. No-ops silently if the item has no
        /// <c>LocationComponent</c> (already picked up — acceptable race condition).
        /// </summary>
        void MoveToInventory(uint itemEntityId, uint holderEntityId);

        /// <summary>
        /// Moves <paramref name="itemEntityId"/> from <paramref name="holderEntityId"/>'s inventory
        /// to the ground in <paramref name="roomEntityId"/>: removes the item id from
        /// <c>InventoryComponent.ItemEntityIds</c> and attaches a <c>LocationComponent</c>.
        /// </summary>
        void DropToRoom(uint itemEntityId, uint holderEntityId, uint roomEntityId);

        /// <summary>
        /// Moves <paramref name="itemEntityId"/> from <paramref name="fromHolderEntityId"/>'s
        /// <c>InventoryComponent</c> to <paramref name="toHolderEntityId"/>'s
        /// <c>InventoryComponent</c>: removes the item id from the source holder's list and
        /// appends it to the destination's.
        ///
        /// <para>
        /// Touches <b>no</b> <c>LocationComponent</c> and <b>no</b> <c>BlueprintComponent</c>
        /// (INV-21). The item must not be on the ground — if neither holder has it in their
        /// inventory, the operation is a silent no-op (acceptable race condition, mirrors the
        /// <c>MoveToInventory</c> precedent).
        /// </para>
        ///
        /// <para>
        /// Reusable by player-trade, banking, give-to-NPC, and any future feature that needs an
        /// inventory→inventory transfer (INV-19). Does not publish events; the caller is
        /// responsible for that (INV-5).
        /// </para>
        /// </summary>
        void MoveBetweenInventories(uint itemEntityId, uint fromHolderEntityId, uint toHolderEntityId);
    }
}
