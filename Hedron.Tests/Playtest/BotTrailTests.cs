using System.Linq;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>P4 — the route a recovering bot retraces.</summary>
    public sealed class BotTrailTests
    {
        private static WalkerStep To(string line, string room) => new(line, new StepExpectation(StepExpectationKind.MovedTo, room));

        private static BotTrail Trail(params WalkerStep[] steps)
        {
            var trail = new BotTrail();
            foreach (var step in steps)
                trail.Record(step);
            return trail;
        }

        private static string[] Lines(BotTrail trail) => trail.Steps.Select(s => s.Do).ToArray();

        [Fact]
        public void Steps_are_kept_in_order_and_non_movement_steps_are_ignored()
        {
            var trail = Trail(
                To("north", "room.a"), new WalkerStep("look", StepExpectation.Succeeded),
                new WalkerStep("up", new StepExpectation(StepExpectationKind.Moved)), To("east", "room.b"));

            Assert.Equal(new[] { "north", "east" }, Lines(trail));
        }

        [Fact]
        public void Returning_to_a_room_cuts_the_loop()
        {
            var trail = Trail(To("north", "room.a"), To("east", "room.b"), To("south", "room.c"), To("west", "room.a"), To("up", "room.d"));

            Assert.Equal(new[] { "north", "up" }, Lines(trail));
        }

        [Fact]
        public void A_loop_through_the_starting_room_is_kept_and_still_replays_in_order()
        {
            // start -north-> a -south-> start -east-> b: the start is never an entry, so nothing is cut.
            var trail = Trail(To("north", "room.a"), To("south", "room.start"), To("east", "room.b"));

            Assert.Equal(new[] { "north", "south", "east" }, Lines(trail));
        }

        [Fact]
        public void Truncate_keeps_the_first_steps_and_clear_empties_it()
        {
            var trail = Trail(To("north", "room.a"), To("east", "room.b"), To("south", "room.c"));

            trail.TruncateTo(5);
            Assert.Equal(3, trail.Steps.Count);
            trail.TruncateTo(1);
            Assert.Equal(new[] { "north" }, Lines(trail));
            trail.Clear();
            Assert.Empty(trail.Steps);
        }
    }
}
