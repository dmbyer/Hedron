using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// One bot's progress state for stuck detection (immutable). <see cref="QuietSince"/> is the latest of the
    /// bot's last progress, its last exempt (waiting) step, its last stuck event and its entry; the bot is stuck
    /// when the current tick is at least the window past it. <see cref="CurrentRoom"/> follows the bot's moves so
    /// the runner can read that room's spawn state; <see cref="Visited"/> is the rooms it has been in (entity ids,
    /// harness-side only).
    /// </summary>
    public sealed record StuckState(long LastProgressTick, long QuietSince, uint? CurrentRoom, IReadOnlySet<uint> Visited);

    /// <summary>
    /// What <see cref="IPlaytestStuckDetector.Judge"/> needs for one bot at one tick: the bot's current phase kind
    /// (<c>null</c> once it is done), whether its hunt target is absent from its room while the spawn slot refills,
    /// and the window.
    /// </summary>
    public sealed record StuckContext(long Tick, WalkerPhaseKind? PhaseKind, bool TargetRefilling, int Window);

    /// <summary>A stuck verdict: the tick it was judged at and the tick of the bot's last progress.</summary>
    public sealed record StuckVerdict(long Tick, long LastProgressTick);

    /// <summary>
    /// The one definition of "no progress" (R7–R9), judged from the run's recorded facts. Pure: it reads nothing
    /// but its arguments, and the runner is the only caller. A policy never sees it; its verdict reaches the bot
    /// as a harness control (decision A1).
    /// </summary>
    public interface IPlaytestStuckDetector
    {
        /// <summary>The state of a bot entering at <paramref name="tick"/> in <paramref name="startingRoom"/>.</summary>
        StuckState Start(uint? startingRoom, long tick);

        /// <summary>Folds the bot's new facts: progress resets the quiet clock; a move updates the current room.</summary>
        StuckState Fold(StuckState state, IEnumerable<PlaytestFact> facts);

        /// <summary>
        /// Judges the bot at <paramref name="context"/>'s tick. An exempt step (a <c>wait</c>, <c>rest</c> or <c>recover</c> phase, or a
        /// hunt whose target slot is refilling) restarts the quiet clock and is never stuck. A verdict also restarts it,
        /// so the next stuck event needs a full new window.
        /// </summary>
        (StuckState State, StuckVerdict? Verdict) Judge(StuckState state, StuckContext context);
    }

    /// <inheritdoc />
    public sealed class PlaytestStuckDetector : IPlaytestStuckDetector
    {
        public StuckState Start(uint? startingRoom, long tick)
        {
            var visited = new HashSet<uint>();
            if (startingRoom is { } room)
                visited.Add(room);
            return new StuckState(tick, tick, startingRoom, visited);
        }

        public StuckState Fold(StuckState state, IEnumerable<PlaytestFact> facts)
        {
            var last = state.LastProgressTick;
            var quiet = state.QuietSince;
            var room = state.CurrentRoom;
            HashSet<uint>? visited = null;

            foreach (var fact in facts)
            {
                var progress = false;
                switch (fact.Kind)
                {
                    case FactKind.Moved:
                        room = fact.ToRoom ?? room;
                        if (fact.ToRoom is { } to && !state.Visited.Contains(to) && (visited ??= new HashSet<uint>(state.Visited)).Add(to))
                            progress = true;
                        break;
                    case FactKind.Respawned:
                        room = fact.ToRoom ?? room; // the bot woke elsewhere: not progress
                        break;
                    case FactKind.XpAwarded or FactKind.CoinAwarded or FactKind.Sold or FactKind.Bought
                        or FactKind.Killed or FactKind.Improved or FactKind.PickedUp:
                        progress = true;
                        break;
                }

                if (progress)
                {
                    if (fact.Tick > last)
                        last = fact.Tick;
                    if (fact.Tick > quiet)
                        quiet = fact.Tick;
                }
            }

            return state with { LastProgressTick = last, QuietSince = quiet, CurrentRoom = room, Visited = visited ?? state.Visited };
        }

        public (StuckState State, StuckVerdict? Verdict) Judge(StuckState state, StuckContext context)
        {
            if (context.PhaseKind is not { } kind)
                return (state, null); // done: never stuck

            var exempt = kind is WalkerPhaseKind.Wait or WalkerPhaseKind.Rest or WalkerPhaseKind.Recover
                         || (kind is WalkerPhaseKind.Hunt or WalkerPhaseKind.SeekDeath && context.TargetRefilling);
            if (exempt)
                return (state with { QuietSince = context.Tick }, null);

            if (context.Tick - state.QuietSince >= context.Window)
                return (state with { QuietSince = context.Tick }, new StuckVerdict(context.Tick, state.LastProgressTick));

            return (state, null);
        }
    }
}
