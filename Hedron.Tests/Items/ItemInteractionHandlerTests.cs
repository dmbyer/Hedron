using System;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Items;
using Hedron.Core.Modules.Items.Events;
using Hedron.Core.Modules.Items.Handlers;
using Hedron.Tests.Harness;
using Xunit;
using static Hedron.Core.Modules.Items.ItemNarrationKind;
using static Hedron.Core.Output.NarrationPerspective;

namespace Hedron.Tests.Items
{
    /// <summary>
    /// PT-1 T27 — the four <see cref="ItemInteractionHandler"/> and four
    /// <see cref="EquipmentInteractionHandler"/> sites emit <see cref="ItemNarrationMessage"/>
    /// (room line first, then the actor's line, as before).
    /// </summary>
    public sealed class ItemInteractionHandlerTests
    {
        private const uint Room = 1, Witness = 998, Bystander = 999;
        private readonly EntityService _ecs = new();
        private readonly RecordingBroadcastSystem _broadcast = new();
        private readonly uint _player, _item;

        public ItemInteractionHandlerTests()
        {
            _player = new EntityBuilder(_ecs).AsPlayer().With(new PlayerComponent { DisplayName = "Bota" }).InRoom(Room).Build();
            _item = new EntityBuilder(_ecs).With(new ItemDataComponent { Name = "training stick" }).Build();
        }

        private void Sent(int i, ItemNarrationMessage expected, (bool, bool, bool) reach) =>
            NarrationAssert.Sent(_broadcast.RoomAudiences, i, expected, _player, Witness, Bystander, reach);

        [Fact]
        public async Task Pickup_narrates_to_the_room_and_to_the_actor()
        {
            await new ItemInteractionHandler(_ecs, _broadcast).HandleAsync(new ItemPickedUpEvent(_player, _item, Room));

            Sent(0, new(PickedUp, Others, "Bota", "training stick", "Bota picks up training stick."), (false, true, true));
            Sent(1, new(PickedUp, Self, "Bota", "training stick", "You pick up training stick."), (true, false, false));
        }

        [Fact]
        public async Task Drop_narrates_to_the_room_and_to_the_actor()
        {
            await new ItemInteractionHandler(_ecs, _broadcast).HandleAsync(new ItemDroppedEvent(_player, _item, Room));

            Sent(0, new(Dropped, Others, "Bota", "training stick", "Bota drops training stick."), (false, true, true));
            Sent(1, new(Dropped, Self, "Bota", "training stick", "You drop training stick."), (true, false, false));
        }

        [Fact]
        public async Task Wear_narrates_to_the_room_and_to_the_actor()
        {
            await new EquipmentInteractionHandler(_ecs, _broadcast).HandleAsync(
                new ItemEquippedEvent(_player, _item, Array.Empty<WornSlot>()));

            Sent(0, new(Worn, Others, "Bota", "training stick", "Bota wears training stick."), (false, true, true));
            Sent(1, new(Worn, Self, "Bota", "training stick", "You wear training stick."), (true, false, false));
        }

        [Fact]
        public async Task Remove_narrates_to_the_room_and_to_the_actor()
        {
            await new EquipmentInteractionHandler(_ecs, _broadcast).HandleAsync(
                new ItemUnequippedEvent(_player, _item, Array.Empty<WornSlot>()));

            Sent(0, new(Removed, Others, "Bota", "training stick", "Bota removes training stick."), (false, true, true));
            Sent(1, new(Removed, Self, "Bota", "training stick", "You remove training stick."), (true, false, false));
        }
    }
}
