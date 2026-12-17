using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Systems.Selection;
using Hedron.Tests.Harness;
using Xunit;
using static Hedron.Tests.Systems.Selection.SelectionFixtures;

namespace Hedron.Tests.Systems.Selection
{
    /// <summary>
    /// Tier 1 — <see cref="RoomContentsSystem"/>: the ordered, observer-scoped, stacked room view
    /// that the room listing and every room finder read (ordinal-targeting P4/P5/P9).
    /// </summary>
    public sealed class RoomContentsSystemTests
    {
        [Fact]
        public void Mobs_stack_by_blueprint_and_name_in_id_order()
        {
            var ecs = new EntityService();
            var field1 = Mob(ecs, "a field rat", "field_rat", keywords: "rat");
            var rat = Mob(ecs, "a rat", "rat", keywords: "rat");
            var field2 = Mob(ecs, "a field rat", "field_rat", keywords: "rat");
            Mob(ecs, "a field rat", "field_rat", room: OtherRoom, keywords: "rat");

            var rows = TestSelection.Rooms(ecs).GetMobs(observerEntityId: 1, Room);

            Assert.Equal(new[] { field1, rat }, rows.Select(r => r.First));
            Assert.Equal(new[] { field1, field2 }, rows[0].Members);
        }

        [Fact]
        public void TryFindMob_counts_the_expanded_order()
        {
            var ecs = new EntityService();
            var field1 = Mob(ecs, "a field rat", "field_rat", keywords: "rat");
            var rat = Mob(ecs, "a rat", "rat", keywords: "rat");
            var field2 = Mob(ecs, "a field rat", "field_rat", keywords: "rat");
            var rooms = TestSelection.Rooms(ecs);

            Assert.True(rooms.TryFindMob(1, Room, TargetSpec.Parse("rat"), out var first));
            Assert.True(rooms.TryFindMob(1, Room, TargetSpec.Parse("2.rat"), out var second));
            Assert.True(rooms.TryFindMob(1, Room, TargetSpec.Parse("3.rat"), out var third));
            Assert.False(rooms.TryFindMob(1, Room, TargetSpec.Parse("4.rat"), out _));
            Assert.Equal((field1, field2, rat), (first, second, third));
        }

        [Fact]
        public void A_renamed_copy_and_a_same_named_other_blueprint_stay_separate()
        {
            var ecs = new EntityService();
            Mob(ecs, "a rat", "rat");
            var renamed = Mob(ecs, "a grey rat", "rat");
            var impostor = Mob(ecs, "a rat", "sewer_rat");

            var rows = TestSelection.Rooms(ecs).GetMobs(1, Room);

            Assert.Equal(3, rows.Count);
            Assert.Contains(rows, r => r.First == renamed);
            Assert.Contains(rows, r => r.First == impostor);
        }

        [Fact]
        public void A_fighting_mob_stacks_with_idle_copies()
        {
            var ecs = new EntityService();
            var idle = Mob(ecs, "a rat", "rat");
            var fighting = Mob(ecs, "a rat", "rat");
            ecs.AddComponent(fighting, new CombatStateComponent());

            var rows = TestSelection.Rooms(ecs).GetMobs(1, Room);

            Assert.Single(rows);
            Assert.Equal(new[] { idle, fighting }, rows[0].Members);
        }

        [Fact]
        public void Players_never_stack_and_exclude_the_observer()
        {
            var ecs = new EntityService();
            var me = Player(ecs, "Me");
            var ann = Player(ecs, "Ann");
            var bob = Player(ecs, "Bob");

            var rows = TestSelection.Rooms(ecs).GetPlayers(me, Room);

            Assert.Equal(new[] { ann, bob }, rows.Select(r => r.First));
            Assert.All(rows, r => Assert.Equal(1, r.Count));
        }

        [Fact]
        public void Items_without_a_blueprint_never_stack()
        {
            var ecs = new EntityService();
            Item(ecs, "a stone", blueprint: null);
            Item(ecs, "a stone", blueprint: null);

            Assert.Equal(2, TestSelection.Rooms(ecs).GetItems(1, Room).Count);
        }

        [Fact]
        public void An_unperceived_mob_is_missing_from_rows_and_takes_no_ordinal()
        {
            var ecs = new EntityService();
            var hidden = Mob(ecs, "a rat", "rat", keywords: "rat");
            var visible = Mob(ecs, "a rat", "rat", keywords: "rat");
            var rooms = TestSelection.Rooms(ecs, new HidingPerception(hidden));

            var rows = rooms.GetMobs(1, Room);

            Assert.Equal(new[] { visible }, rows.Single().Members);
            Assert.True(rooms.TryFindMob(1, Room, TargetSpec.Parse("rat"), out var picked));
            Assert.Equal(visible, picked);
            Assert.False(rooms.TryFindMob(1, Room, TargetSpec.Parse("2.rat"), out _));
        }
    
        [Fact]
        public void TryFindMob_prefix_matches_the_name_or_a_keyword_and_misses_otherwise()
        {
            // Migrated from the retired ICombatSystem.TryFindTargetInRoom tests.
            var ecs = new EntityService();
            var goblin = Mob(ecs, "green goblin", "goblin", Room, "goblin", "creature");
            var rooms = TestSelection.Rooms(ecs);

            Assert.True(rooms.TryFindMob(1, Room, TargetSpec.Parse("gre"), out var byName));
            Assert.True(rooms.TryFindMob(1, Room, TargetSpec.Parse("crea"), out var byKeyword));
            Assert.Equal((goblin, goblin), (byName, byKeyword));
            Assert.False(rooms.TryFindMob(1, Room, TargetSpec.Parse("dragon"), out _));
            Assert.False(rooms.TryFindMob(1, OtherRoom, TargetSpec.Parse("goblin"), out _));
        }
    
        [Fact]
        public void TryFindPlayer_excludes_the_observer_and_counts_other_players_in_id_order()
        {
            var ecs = new EntityService();
            var me = Player(ecs, "Annabel");
            var ann = Player(ecs, "Ann");
            var anna = Player(ecs, "Anna");
            var rooms = TestSelection.Rooms(ecs);

            Assert.True(rooms.TryFindPlayer(me, Room, TargetSpec.Parse("ann"), out var first));
            Assert.Equal(ann, first);
            Assert.True(rooms.TryFindPlayer(me, Room, TargetSpec.Parse("2.ann"), out var second));
            Assert.Equal(anna, second);
            Assert.False(rooms.TryFindPlayer(me, Room, TargetSpec.Parse("3.ann"), out _));
        }
    }
}
