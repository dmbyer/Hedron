using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Account.Components;

namespace Hedron.Tests.Systems.Selection
{
    /// <summary>Entity builders for ordinal-targeting tests (ids are allocated in call order).</summary>
    internal static class SelectionFixtures
    {
        public const uint Room = 9000;
        public const uint OtherRoom = 9001;

        public static uint Mob(EntityService ecs, string name, string blueprint, uint room = Room, params string[] keywords)
        {
            var id = ecs.CreateEntity().Id;
            var data = new MobDataComponent { Name = name, Description = $"{name} description" };
            data.Keywords.AddRange(keywords);
            ecs.AddComponent(id, data);
            ecs.AddComponent(id, new BlueprintComponent { BlueprintId = blueprint });
            ecs.AddComponent(id, new LocationComponent { RoomEntityId = room });
            return id;
        }

        public static uint Item(EntityService ecs, string name, string? blueprint, uint? room = Room, params string[] keywords)
        {
            var id = ecs.CreateEntity().Id;
            var data = new ItemDataComponent { Name = name, Description = $"{name} description" };
            data.Keywords.AddRange(keywords);
            ecs.AddComponent(id, data);
            if (blueprint != null) ecs.AddComponent(id, new BlueprintComponent { BlueprintId = blueprint });
            if (room is { } r) ecs.AddComponent(id, new LocationComponent { RoomEntityId = r });
            return id;
        }

        public static uint Player(EntityService ecs, string name, uint room = Room)
        {
            var id = ecs.CreateEntity().Id;
            ecs.AddComponent(id, new PlayerComponent { DisplayName = name });
            ecs.AddComponent(id, new CharacterComponent());
            ecs.AddComponent(id, new LocationComponent { RoomEntityId = room });
            ecs.AddComponent(id, new InventoryComponent());
            ecs.AddComponent(id, new EquipmentComponent());
            return id;
        }

        /// <summary>Puts an off-ground item into <paramref name="holder"/>'s inventory.</summary>
        public static uint Carried(EntityService ecs, uint holder, string name, string? blueprint, params string[] keywords)
        {
            var id = Item(ecs, name, blueprint, room: null, keywords);
            ecs.TryGet<InventoryComponent>(holder, out var inventory);
            inventory.ItemEntityIds.Add(id);
            return id;
        }
    }
}
