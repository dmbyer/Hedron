using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>P9–P10 — the pure stuck detector: what is progress, what is waiting, and the window boundary.</summary>
    public sealed class PlaytestStuckDetectorTests
    {
        private const int Window = 10;
        private const uint Start = 100;
        private static readonly BotId Bot = new(1);
        private readonly PlaytestStuckDetector _detector = new();

        private static PlaytestFact Fact(long tick, FactKind kind, uint? to = null) =>
            new(tick, 0, Bot, kind, FromRoom: Start, ToRoom: to);

        private static StuckContext Context(long tick, WalkerPhaseKind? kind = WalkerPhaseKind.Walk, bool refilling = false) =>
            new(tick, kind, refilling, Window);

        private StuckState Begin() => _detector.Start(Start, 0);

        public static IEnumerable<object[]> ProgressKinds() =>
            new[]
            {
                FactKind.XpAwarded, FactKind.CoinAwarded, FactKind.Sold, FactKind.Bought,
                FactKind.Killed, FactKind.Improved, FactKind.PickedUp,
            }.Select(k => new object[] { k });

        public static IEnumerable<object[]> NonProgressKinds() =>
            new[]
            {
                FactKind.Command, FactKind.Engaged, FactKind.FightEnded, FactKind.Considered,
                FactKind.Incapacitated, FactKind.Died, FactKind.Respawned, FactKind.Equipped, FactKind.Stuck,
            }.Select(k => new object[] { k });

        [Theory]
        [MemberData(nameof(ProgressKinds))]
        public void Each_progress_kind_resets_the_quiet_clock(FactKind kind)
        {
            var state = _detector.Fold(Begin(), new[] { Fact(7, kind) });

            Assert.Equal((7L, 7L), (state.LastProgressTick, state.QuietSince));
        }

        [Fact]
        public void A_move_into_a_new_room_is_progress_but_a_move_into_a_visited_room_is_not()
        {
            var state = _detector.Fold(Begin(), new[] { Fact(5, FactKind.Moved, to: 200) });
            Assert.Equal(5, state.LastProgressTick);
            Assert.Equal(200u, state.CurrentRoom);

            // Back to the starting room (seeded as visited) and to room 200 again: neither is new.
            state = _detector.Fold(state, new[] { Fact(8, FactKind.Moved, to: Start), Fact(9, FactKind.Moved, to: 200) });
            Assert.Equal(5, state.LastProgressTick);
            Assert.Equal(5, state.QuietSince);
            Assert.Equal(200u, state.CurrentRoom); // the room still follows the bot
        }

        [Theory]
        [MemberData(nameof(NonProgressKinds))]
        public void No_other_fact_kind_is_progress(FactKind kind)
        {
            var state = _detector.Fold(Begin(), new[] { Fact(7, kind) });

            Assert.Equal((0L, 0L), (state.LastProgressTick, state.QuietSince));
        }

        [Fact]
        public void The_window_boundary_is_exclusive_below_and_inclusive_at_the_window()
        {
            var state = Begin();

            var (_, below) = _detector.Judge(state, Context(Window - 1));
            var (_, at) = _detector.Judge(state, Context(Window));

            Assert.Null(below);
            Assert.NotNull(at);
            Assert.Equal((long)Window, at!.Tick);
            Assert.Equal(0, at.LastProgressTick);
        }

        [Fact]
        public void A_respawn_moves_the_current_room_and_is_not_progress()
        {
            var state = _detector.Fold(Begin(), new[] { Fact(5, FactKind.Moved, to: 200), Fact(9, FactKind.Respawned, to: Start) });

            Assert.Equal((uint?)Start, state.CurrentRoom);
            Assert.Equal((5L, 5L), (state.LastProgressTick, state.QuietSince));
        }

        [Fact]
        public void Waiting_phases_are_exempt_and_reset_the_clock()
        {
            foreach (var kind in new[] { WalkerPhaseKind.Wait, WalkerPhaseKind.Rest, WalkerPhaseKind.Recover })
            {
                var (state, verdict) = _detector.Judge(Begin(), Context(Window * 5, kind));

                Assert.Null(verdict);
                Assert.Equal(Window * 5, state.QuietSince);
                // The clock restarted at the exempt step, so a walk right after it is not yet stuck.
                Assert.Null(_detector.Judge(state, Context(Window * 5 + Window - 1)).Verdict);
            }
        }

        [Fact]
        public void A_hunt_whose_target_slot_is_refilling_is_exempt_and_one_that_is_not_is_stuck()
        {
            foreach (var kind in new[] { WalkerPhaseKind.Hunt, WalkerPhaseKind.SeekDeath })
            {
                Assert.Null(_detector.Judge(Begin(), Context(Window, kind, refilling: true)).Verdict);
                Assert.NotNull(_detector.Judge(Begin(), Context(Window, kind, refilling: false)).Verdict);
            }

            // Refilling exempts only a hunt: a walker waiting in a room for no reason is still stuck.
            Assert.NotNull(_detector.Judge(Begin(), Context(Window, WalkerPhaseKind.Walk, refilling: true)).Verdict);
        }

        [Fact]
        public void After_a_verdict_the_clock_restarts_and_a_second_event_needs_a_full_new_window()
        {
            var (state, first) = _detector.Judge(Begin(), Context(Window));
            Assert.NotNull(first);

            Assert.Null(_detector.Judge(state, Context(Window + Window - 1)).Verdict);
            var (_, second) = _detector.Judge(state, Context(Window + Window));
            Assert.NotNull(second);
            Assert.Equal(0, second!.LastProgressTick); // no progress in between
        }

        [Fact]
        public void A_bot_with_no_phase_is_never_stuck()
        {
            Assert.Null(_detector.Judge(Begin(), Context(Window * 100, kind: null)).Verdict);
        }

        [Fact]
        public void Progress_stamped_at_the_judging_tick_prevents_the_verdict_at_that_tick()
        {
            // quietSince + Window would be stuck, but a kill stamped at exactly that tick resets the clock first.
            var folded = _detector.Fold(Begin(), new[] { Fact(Window, FactKind.Killed) });

            Assert.Null(_detector.Judge(folded, Context(Window)).Verdict);
        }
    }
}
