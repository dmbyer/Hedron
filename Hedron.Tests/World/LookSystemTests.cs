using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.World.Systems;
using Hedron.Core.Systems.Selection;
using Hedron.Tests.Harness;
using Xunit;
using static Hedron.Tests.Systems.Selection.SelectionFixtures;

namespace Hedron.Tests.World
{
    /// <summary>
    /// Tier 1 — <see cref="LookSystem"/>: one ordinal sequence across players → mobs → room items
    /// → inventory → equipment (ordinal-targeting P10).
    /// </summary>
    public sealed class LookSystemTests
    {
        private static LookSystem Build(EntityService ecs) =>
            new(ecs, TestSelection.Rooms(ecs), TestSelection.Items(ecs), TestSelection.Equipment(ecs));

        [Fact]
        public void Counts_one_sequence_from_players_through_carried_items()
        {
            var ecs = new EntityService();
            var me = Player(ecs, "Me");
            var ratty = Player(ecs, "Ratty");
            var field1 = Mob(ecs, "a field rat", "field_rat", keywords: "rat");
            var rat = Mob(ecs, "a rat", "rat", keywords: "rat");
            var field2 = Mob(ecs, "a field rat", "field_rat", keywords: "rat");
            var pelt = Carried(ecs, me, "a rat pelt", "pelt", "rat");
            var look = Build(ecs);

            uint Pick(string typed) =>
                look.TryFindTarget(me, Room, TargetSpec.Parse(typed), out var id) ? id : 0;

            Assert.Equal(ratty, Pick("rat"));
            Assert.Equal(field1, Pick("2.rat"));
            Assert.Equal(field2, Pick("3.rat"));
            Assert.Equal(rat, Pick("4.rat"));
            Assert.Equal(pelt, Pick("5.rat"));
            Assert.Equal(0u, Pick("6.rat"));
        }

        [Fact]
        public void Room_items_come_after_mobs_and_worn_items_come_last()
        {
            var ecs = new EntityService();
            var me = Player(ecs, "Me");
            var ground = Item(ecs, "a ring of brass", "brass_ring", keywords: "ring");
            var ringMob = Mob(ecs, "a ringtail", "ringtail", keywords: "ringtail");
            var worn = Item(ecs, "a gold ring", "gold_ring", room: null, keywords: "ring");
            ecs.Get<EquipmentComponent>(me).Slots[Hedron.Core.WornSlot.Finger] = worn;
            var look = Build(ecs);

            Assert.True(look.TryFindTarget(me, Room, TargetSpec.Parse("ring"), out var first));
            Assert.True(look.TryFindTarget(me, Room, TargetSpec.Parse("2.ring"), out var second));
            Assert.True(look.TryFindTarget(me, Room, TargetSpec.Parse("3.ring"), out var third));
            Assert.Equal((ringMob, ground, worn), (first, second, third));
        }

        [Fact]
        public void Describe_returns_the_mob_description_and_an_empty_one_for_a_player()
        {
            var ecs = new EntityService();
            var ann = Player(ecs, "Ann");
            var rat = Mob(ecs, "a rat", "rat");
            var look = Build(ecs);

            Assert.Equal(new LookReadout("a rat", "a rat description"), look.Describe(rat));
            Assert.Equal(new LookReadout("Ann", string.Empty), look.Describe(ann));
        }
    }
}
